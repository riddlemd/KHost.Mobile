namespace KHost.Mobile.UnitTests.Clients.Fallback;

// A clock the test moves by hand. Only the timestamp side matters: PrimaryOutage measures elapsed time, never wall time.
internal sealed class ManualClock : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;
}
