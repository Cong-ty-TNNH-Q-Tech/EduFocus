using EduFocus.Cloud.Contracts.Sync;

namespace EduFocus.Cloud.Contracts.Protection;

public sealed record ProtectionStateDto(
    Guid DeviceId,
    string DeviceName,
    bool HasState,
    bool? Enabled,
    ProtectionStateSource? Source,
    DateTimeOffset? ScheduleOverrideUntilUtc,
    DateTimeOffset? LastChangedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    DateTimeOffset? LastSeenAtUtc,
    DateTimeOffset ServerTimeUtc);
