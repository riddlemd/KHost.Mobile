namespace KHost.Mobile.Clients.MusicBrainz;

/// <summary>
/// Spaces MusicBrainz requests at least <see cref="Interval"/> apart across the whole app. MusicBrainz allows one
/// request a second per client and answers 503 to anything faster. Our own calls are the only ones we can pace,
/// so every request waits its turn here. One instance (a singleton); the typed clients are transient.
/// </summary>
internal sealed class MusicBrainzThrottle(TimeSpan? interval = null, TimeProvider? time = null)
{
    /// <summary>A little over MusicBrainz's 1 s, because their counter and our clock don't tick together.</summary>
    public TimeSpan Interval { get; } = interval ?? TimeSpan.FromMilliseconds(1100);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long? _last;

    /// <summary>Waits until a request may go out, then claims that slot.</summary>
    public async Task WaitTurnAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_last is long last && Interval - _time.GetElapsedTime(last) is { Ticks: > 0 } remaining)
                await Task.Delay(remaining, _time, cancellationToken).ConfigureAwait(false);
            _last = _time.GetTimestamp();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Backs off after MusicBrainz answered 503 (it sheds load even from clients under the limit), then claims the
    /// next slot. Two intervals: long enough for its counter to move on, short enough to keep a background lookup
    /// from feeling stuck.
    /// </summary>
    public async Task BackOffAsync(CancellationToken cancellationToken = default)
    {
        if (Interval > TimeSpan.Zero)
            await Task.Delay(Interval * 2, _time, cancellationToken).ConfigureAwait(false);
        await WaitTurnAsync(cancellationToken).ConfigureAwait(false);
    }
}
