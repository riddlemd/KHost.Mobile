using KHost.Mobile.Clients.MusicBrainz;
using Xunit;

namespace KHost.Mobile.UnitTests.Clients.MusicBrainz;

public class MusicBrainzThrottleTests
{
    [Fact]
    public async Task The_first_request_goes_straight_out()
    {
        var throttle = new MusicBrainzThrottle(TimeSpan.FromHours(1));

        var turn = throttle.WaitTurnAsync();

        Assert.True(turn.IsCompletedSuccessfully);
        await turn;
    }

    [Fact]
    public async Task The_next_request_waits_out_the_interval()
    {
        var throttle = new MusicBrainzThrottle(TimeSpan.FromMilliseconds(300));
        await throttle.WaitTurnAsync();

        var started = TimeProvider.System.GetTimestamp();
        await throttle.WaitTurnAsync();

        // A little slack below 300 ms for timer granularity; the point is it waited rather than firing at once.
        Assert.True(TimeProvider.System.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(250));
    }

    [Fact]
    public async Task A_cancelled_wait_gives_up_its_turn()
    {
        var throttle = new MusicBrainzThrottle(TimeSpan.FromHours(1));
        await throttle.WaitTurnAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => throttle.WaitTurnAsync(cts.Token));
    }

    [Fact]
    public async Task Backing_off_waits_two_intervals_before_the_retry()
    {
        var throttle = new MusicBrainzThrottle(TimeSpan.FromMilliseconds(150));
        await throttle.WaitTurnAsync();

        var started = TimeProvider.System.GetTimestamp();
        await throttle.BackOffAsync();

        Assert.True(TimeProvider.System.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(250));
    }

    [Fact]
    public void Defaults_to_a_little_over_musicbrainzs_one_request_a_second()
        => Assert.Equal(TimeSpan.FromMilliseconds(1100), new MusicBrainzThrottle().Interval);
}
