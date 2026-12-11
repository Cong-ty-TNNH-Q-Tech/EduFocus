using System.Globalization;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Preferences;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.Core.Presentation;

public interface IParentDataService
{
    Task<IReadOnlyList<DailySummaryDto>> GetDailyAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    Task<NotificationListResponse> GetNotificationsAsync(
        int limit,
        string? before,
        CancellationToken cancellationToken = default);

    Task<NotificationDto> GetNotificationAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SessionReportSummaryDto>> GetSessionReportsAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SessionReportSummaryDto>> GetSessionReportsPageAsync(
        DateOnly from,
        DateOnly to,
        int limit,
        int offset,
        CancellationToken cancellationToken = default) =>
        offset == 0
            ? GetSessionReportsAsync(from, to, cancellationToken)
            : Task.FromResult<IReadOnlyList<SessionReportSummaryDto>>([]);

    Task<SessionReportDetailDto> GetSessionReportAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task DeleteSessionReportAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<NotificationPreferencesDto> GetPreferencesAsync(
        CancellationToken cancellationToken = default);

    Task<NotificationPreferencesDto> UpdatePreferencesAsync(
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default);

    Task<ProtectionStateDto?> GetProtectionStateAsync(
        Guid? deviceId = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<ProtectionStateDto?>(null);

    Task<CommandDto> CreateCommandAsync(
        CreateCommandRequest request,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    Task<CommandDto> GetCommandAsync(
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

public sealed class ParentDataService(ICloudApiClient api) : IParentDataService
{
    public async Task<IReadOnlyList<DailySummaryDto>> GetDailyAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/v1/reports/daily?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
        return await api.GetAsync<List<DailySummaryDto>>(
            path,
            cancellationToken: cancellationToken) ?? [];
    }

    public Task<NotificationListResponse> GetNotificationsAsync(
        int limit,
        string? before,
        CancellationToken cancellationToken = default)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"/v1/notifications?limit={limit}");
        if (!string.IsNullOrWhiteSpace(before))
            path += "&before=" + Uri.EscapeDataString(before);

        return api.GetAsync<NotificationListResponse>(path, cancellationToken: cancellationToken);
    }

    public Task<NotificationDto> GetNotificationAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        api.GetAsync<NotificationDto>(
            $"/v1/notifications/{id:D}",
            cancellationToken: cancellationToken);

    public async Task<IReadOnlyList<SessionReportSummaryDto>> GetSessionReportsAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/v1/reports/sessions?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
        return await api.GetAsync<List<SessionReportSummaryDto>>(
            path,
            cancellationToken: cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<SessionReportSummaryDto>> GetSessionReportsPageAsync(
        DateOnly from,
        DateOnly to,
        int limit,
        int offset,
        CancellationToken cancellationToken = default)
    {
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/v1/reports/sessions?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&limit={limit}&offset={offset}");
        return await api.GetAsync<List<SessionReportSummaryDto>>(
            path,
            cancellationToken: cancellationToken) ?? [];
    }

    public Task<SessionReportDetailDto> GetSessionReportAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default) =>
        api.GetAsync<SessionReportDetailDto>(
            $"/v1/reports/sessions/{sessionId:D}",
            cancellationToken: cancellationToken);

    public Task DeleteSessionReportAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default) =>
        api.DeleteAsync(
            $"/v1/reports/sessions/{sessionId:D}",
            cancellationToken: cancellationToken);

    public Task<NotificationPreferencesDto> GetPreferencesAsync(
        CancellationToken cancellationToken = default) =>
        api.GetAsync<NotificationPreferencesDto>("/v1/preferences", cancellationToken: cancellationToken);

    public Task<NotificationPreferencesDto> UpdatePreferencesAsync(
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default) =>
        api.PutAsync<UpdateNotificationPreferencesRequest, NotificationPreferencesDto>(
            "/v1/preferences",
            request,
            cancellationToken: cancellationToken);

    public async Task<ProtectionStateDto?> GetProtectionStateAsync(
        Guid? deviceId = null,
        CancellationToken cancellationToken = default) =>
        await api.GetProtectionStateAsync(deviceId, cancellationToken);

    public Task<CommandDto> CreateCommandAsync(
        CreateCommandRequest request,
        CancellationToken cancellationToken = default) =>
        api.CreateCommandAsync(request, cancellationToken);

    public Task<CommandDto> GetCommandAsync(
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        api.GetCommandAsync(commandId, cancellationToken);
}
