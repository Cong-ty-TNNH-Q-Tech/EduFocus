using CommunityToolkit.Mvvm.ComponentModel;

namespace EduFocus.Parent.Core;

public sealed partial class AppState : ObservableObject
{
    private long _linkGeneration;

    [ObservableProperty]
    private string? cloudBaseUrl;

    [ObservableProperty]
    private bool isLinked;

    [ObservableProperty]
    private Guid? familyId;

    [ObservableProperty]
    private Guid? deviceId;

    [ObservableProperty]
    private string? timeZone;

    [ObservableProperty]
    private string? desktopName;

    [ObservableProperty]
    private bool hasPendingRevoke;

    /// <summary>
    /// Monotonically increasing epoch incremented whenever the active family link
    /// is claimed, replaced, or unlinked (#169). Allows <c>SessionExpiryService</c>
    /// to ignore late 401 responses belonging to an earlier pairing.
    /// </summary>
    public long LinkGeneration => Interlocked.Read(ref _linkGeneration);

    public long AdvanceLinkGeneration() => Interlocked.Increment(ref _linkGeneration);
}
