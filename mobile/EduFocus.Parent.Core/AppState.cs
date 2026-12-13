using CommunityToolkit.Mvvm.ComponentModel;

namespace EduFocus.Parent.Core;

public readonly record struct AppLinkSnapshot(
    long LinkGeneration,
    bool IsLinked,
    bool IsTransitioning,
    string? CloudBaseUrl,
    Guid? FamilyId,
    Guid? DeviceId);

public sealed class AppState : ObservableObject
{
    private readonly object _snapshotGate = new();
    private long _linkGeneration;
    private bool _isLinkTransitioning;
    private string? _cloudBaseUrl;
    private bool _isLinked;
    private Guid? _familyId;
    private Guid? _deviceId;
    private string? _timeZone;
    private string? _desktopName;
    private bool _hasPendingRevoke;

    public string? CloudBaseUrl
    {
        get { lock (_snapshotGate) return _cloudBaseUrl; }
        set
        {
            bool changed;
            lock (_snapshotGate)
            {
                changed = !string.Equals(_cloudBaseUrl, value, StringComparison.Ordinal);
                _cloudBaseUrl = value;
            }

            if (changed)
                OnPropertyChanged();
        }
    }

    public bool IsLinked
    {
        get { lock (_snapshotGate) return _isLinked; }
        set
        {
            bool changed;
            lock (_snapshotGate)
            {
                changed = _isLinked != value;
                _isLinked = value;
                _isLinkTransitioning = false;
            }

            if (changed)
                OnPropertyChanged();
        }
    }

    public Guid? FamilyId
    {
        get { lock (_snapshotGate) return _familyId; }
        set
        {
            bool changed;
            lock (_snapshotGate)
            {
                changed = _familyId != value;
                _familyId = value;
            }

            if (changed)
                OnPropertyChanged();
        }
    }

    public Guid? DeviceId
    {
        get { lock (_snapshotGate) return _deviceId; }
        set
        {
            bool changed;
            lock (_snapshotGate)
            {
                changed = _deviceId != value;
                _deviceId = value;
            }

            if (changed)
                OnPropertyChanged();
        }
    }

    public string? TimeZone
    {
        get { lock (_snapshotGate) return _timeZone; }
        set
        {
            bool changed;
            lock (_snapshotGate)
            {
                changed = !string.Equals(_timeZone, value, StringComparison.Ordinal);
                _timeZone = value;
            }

            if (changed)
                OnPropertyChanged();
        }
    }

    public string? DesktopName
    {
        get { lock (_snapshotGate) return _desktopName; }
        set
        {
            bool changed;
            lock (_snapshotGate)
            {
                changed = !string.Equals(_desktopName, value, StringComparison.Ordinal);
                _desktopName = value;
            }

            if (changed)
                OnPropertyChanged();
        }
    }

    public bool HasPendingRevoke
    {
        get { lock (_snapshotGate) return _hasPendingRevoke; }
        set
        {
            bool changed;
            lock (_snapshotGate)
            {
                changed = _hasPendingRevoke != value;
                _hasPendingRevoke = value;
            }

            if (changed)
                OnPropertyChanged();
        }
    }

    /// <summary>
    /// Monotonically increasing epoch incremented whenever the active family link
    /// is claimed, replaced, or unlinked (#169, #217). Allows <c>SessionExpiryService</c>,
    /// <c>CloudApiClient</c>, and <c>PushStreamClient</c> to detect link transitions atomically.
    /// </summary>
    public long LinkGeneration
    {
        get { lock (_snapshotGate) return _linkGeneration; }
    }

    public bool IsLinkTransitioning
    {
        get { lock (_snapshotGate) return _isLinkTransitioning; }
    }

    public AppLinkSnapshot GetLinkSnapshot()
    {
        lock (_snapshotGate)
        {
            return new AppLinkSnapshot(
                _linkGeneration,
                _isLinked,
                _isLinkTransitioning,
                _cloudBaseUrl,
                _familyId,
                _deviceId);
        }
    }

    public long AdvanceLinkGeneration()
    {
        lock (_snapshotGate)
        {
            return ++_linkGeneration;
        }
    }

    public long BeginLinkTransition()
    {
        lock (_snapshotGate)
        {
            _isLinkTransitioning = true;
            return ++_linkGeneration;
        }
    }

    public void EndLinkTransition()
    {
        lock (_snapshotGate)
        {
            _isLinkTransitioning = false;
        }
    }

    public void CommitLinkTransition(
        string cloudBaseUrl,
        Guid familyId,
        Guid deviceId,
        string? timeZone,
        string? desktopName)
    {
        bool urlChanged;
        bool linkedChanged;
        bool familyChanged;
        bool deviceChanged;
        bool tzChanged;
        bool nameChanged;

        lock (_snapshotGate)
        {
            urlChanged = !string.Equals(_cloudBaseUrl, cloudBaseUrl, StringComparison.Ordinal);
            linkedChanged = !_isLinked;
            familyChanged = _familyId != familyId;
            deviceChanged = _deviceId != deviceId;
            tzChanged = !string.Equals(_timeZone, timeZone, StringComparison.Ordinal);
            nameChanged = !string.Equals(_desktopName, desktopName, StringComparison.Ordinal);

            _cloudBaseUrl = cloudBaseUrl;
            _isLinked = true;
            _familyId = familyId;
            _deviceId = deviceId;
            _timeZone = timeZone;
            _desktopName = desktopName;
            _isLinkTransitioning = false;
        }

        if (urlChanged) OnPropertyChanged(nameof(CloudBaseUrl));
        if (linkedChanged) OnPropertyChanged(nameof(IsLinked));
        if (familyChanged) OnPropertyChanged(nameof(FamilyId));
        if (deviceChanged) OnPropertyChanged(nameof(DeviceId));
        if (tzChanged) OnPropertyChanged(nameof(TimeZone));
        if (nameChanged) OnPropertyChanged(nameof(DesktopName));
    }

    public void CommitUnlinked(string? cloudBaseUrl = null, bool updateCloudBaseUrl = false)
    {
        bool urlChanged = false;
        bool linkedChanged;
        bool familyChanged;
        bool deviceChanged;
        bool tzChanged;
        bool nameChanged;

        lock (_snapshotGate)
        {
            if (updateCloudBaseUrl)
            {
                urlChanged = !string.Equals(_cloudBaseUrl, cloudBaseUrl, StringComparison.Ordinal);
                _cloudBaseUrl = cloudBaseUrl;
            }

            linkedChanged = _isLinked;
            familyChanged = _familyId is not null;
            deviceChanged = _deviceId is not null;
            tzChanged = _timeZone is not null;
            nameChanged = _desktopName is not null;

            _isLinked = false;
            _familyId = null;
            _deviceId = null;
            _timeZone = null;
            _desktopName = null;
            _isLinkTransitioning = false;
        }

        if (urlChanged) OnPropertyChanged(nameof(CloudBaseUrl));
        if (linkedChanged) OnPropertyChanged(nameof(IsLinked));
        if (familyChanged) OnPropertyChanged(nameof(FamilyId));
        if (deviceChanged) OnPropertyChanged(nameof(DeviceId));
        if (tzChanged) OnPropertyChanged(nameof(TimeZone));
        if (nameChanged) OnPropertyChanged(nameof(DesktopName));
    }
}
