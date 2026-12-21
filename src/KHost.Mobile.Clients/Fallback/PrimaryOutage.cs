namespace KHost.Mobile.Clients.Fallback;

/// <summary>
/// Remembers that the primary catalogue (Deezer, behind both search and cover art) recently failed while the
/// fallback answered, so the next few minutes go straight to the fallback instead of paying for a dead request on
/// every keystroke. One instance, shared by both fallbacks: a Deezer outage seen by search is the same outage for art.
/// </summary>
/// <remarks>
/// Only a failure the fallback survived counts. When both fail the phone is offline (or everything is down), and
/// resting Deezer then would just send the first searches after reconnecting to the tighter-limited fallback.
/// After the rest, Deezer is tried again, so a short blip heals itself and a permanent shutdown costs one probe per
/// rest period. Elapsed time comes from <see cref="TimeProvider.GetTimestamp"/>, never the wall clock.
/// </remarks>
internal sealed class PrimaryOutage(TimeProvider? time = null)
{
    /// <summary>How long the primary is skipped after a failure the fallback covered.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _lock = new();
    private long? _failedAt;

    /// <summary>Whether the primary should be skipped right now.</summary>
    public bool IsResting
    {
        get
        {
            lock (_lock)
                return _failedAt is long at && _time.GetElapsedTime(at) < Rest;
        }
    }

    /// <summary>The primary failed and the fallback answered: rest the primary.</summary>
    public void Failed()
    {
        lock (_lock)
            _failedAt = _time.GetTimestamp();
    }

    /// <summary>The primary answered: it's healthy again.</summary>
    public void Recovered()
    {
        lock (_lock)
            _failedAt = null;
    }
}
