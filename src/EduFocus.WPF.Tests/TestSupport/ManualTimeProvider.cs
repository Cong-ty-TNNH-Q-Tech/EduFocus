namespace EduFocus.WPF.Tests.TestSupport;

internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly TimeZoneInfo? _localTimeZone;

    public ManualTimeProvider(DateTimeOffset utcNow, TimeZoneInfo? localTimeZone = null)
    {
        UtcNow = utcNow;
        _localTimeZone = localTimeZone;
    }

    public DateTimeOffset UtcNow { get; set; }

    public override TimeZoneInfo LocalTimeZone => _localTimeZone ?? base.LocalTimeZone;

    public override DateTimeOffset GetUtcNow() => UtcNow;

    public void Advance(TimeSpan delta) => UtcNow += delta;
}
