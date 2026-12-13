namespace EduFocus.Parent.Core.Snapshots;

/// <summary>
/// Thread-safe reference-counted tracker for Android <c>WindowManagerFlags.Secure</c>
/// (<c>ADR-24 §3.4</c>, Issue #222). Ensures <c>holdsScope</c> is set to <see langword="true"/>
/// strictly AFTER the underlying window flag has been applied and the reference count has
/// been incremented, preventing missing <c>FLAG_SECURE</c> when <c>Activity.Window</c> is
/// transiently <see langword="null"/> and preventing premature flag removal across overlapping
/// modal page transitions.
/// </summary>
public sealed class FlagSecureScopeTracker
{
    private readonly object _gate = new();
    private int _scopeCount;
    private bool _windowHadPreExistingSecureFlag;

    public int ActiveScopeCount
    {
        get
        {
            lock (_gate)
            {
                return _scopeCount;
            }
        }
    }

    public bool TryAcquire(
        ref bool holdsScope,
        Func<(bool Applied, bool HadPreExistingFlag)> tryApplySecureFlag)
    {
        ArgumentNullException.ThrowIfNull(tryApplySecureFlag);

        lock (_gate)
        {
            if (holdsScope)
                return true;

            try
            {
                var (applied, hadPreExisting) = tryApplySecureFlag();
                if (!applied)
                    return false;

                if (_scopeCount == 0)
                {
                    _windowHadPreExistingSecureFlag = hadPreExisting;
                }

                _scopeCount++;
                holdsScope = true;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public void Release(
        ref bool holdsScope,
        Action clearSecureFlag)
    {
        ArgumentNullException.ThrowIfNull(clearSecureFlag);

        lock (_gate)
        {
            if (!holdsScope)
                return;

            holdsScope = false;
            if (_scopeCount > 0)
                _scopeCount--;

            if (_scopeCount == 0)
            {
                var hadPreExisting = _windowHadPreExistingSecureFlag;
                _windowHadPreExistingSecureFlag = false;
                if (!hadPreExisting)
                {
                    try
                    {
                        clearSecureFlag();
                    }
                    catch
                    {
                    }
                }
            }
        }
    }
}
