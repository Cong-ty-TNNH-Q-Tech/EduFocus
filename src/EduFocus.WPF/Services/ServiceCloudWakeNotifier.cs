using EduFocus.Infrastructure.ServiceControl;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.WPF.Services;

/// <summary>
/// Signals the Windows Service (<c>EduFocusProtection</c>) over the local control
/// pipe whenever the UI pairs/unlinks Cloud Relay or enqueues a user-session
/// attention/activity event (#172), so the service-owned <c>CloudCommandWorker</c>
/// and <c>CloudSyncWorker</c> wake up immediately instead of waiting for their
/// next idle poll. Best-effort and coalesced: pipe errors are ignored because
/// the durable SQLite outbox/link tables are picked up automatically by the service.
/// </summary>
public sealed class ServiceCloudWakeNotifier : ICloudOutboxNotifier
{
    private readonly ServiceControlClient _client;
    private readonly IAppLogger _logger;
    private int _pending;

    public ServiceCloudWakeNotifier(ServiceControlClient client, IAppLogger logger)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public void NotifyNewEvent()
    {
        if (Interlocked.Exchange(ref _pending, 1) != 0)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                await _client.WakeCloudAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Could not send cloud wake hint to protection service ({ex.GetType().Name}); background poll will pick up changes.");
            }
            finally
            {
                Interlocked.Exchange(ref _pending, 0);
            }
        });
    }
}
