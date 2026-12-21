using KHost.Mobile.Abstractions.Clients.Search;
using KHost.Mobile.Clients.Fallback;
using Xunit;

namespace KHost.Mobile.UnitTests.Clients.Fallback;

public class FallbackSongSearchTests
{
    private static readonly IReadOnlyList<SongSearchHit> DeezerHits = [new("Creep", "Radiohead", null, null, null, 0, "Deezer")];
    private static readonly IReadOnlyList<SongSearchHit> ITunesHits = [new("Creep", "Radiohead", null, null, null, 0, "iTunes")];

    private readonly ManualClock _clock = new();

    private (FallbackSongSearch Search, FakeSearch Primary, FakeSearch Fallback, PrimaryOutage Outage) Build(
        Func<CancellationToken, Task<IReadOnlyList<SongSearchHit>?>> primary,
        Func<CancellationToken, Task<IReadOnlyList<SongSearchHit>?>>? fallback = null)
    {
        var p = new FakeSearch(primary);
        var f = new FakeSearch(fallback ?? (_ => Task.FromResult<IReadOnlyList<SongSearchHit>?>(ITunesHits)));
        var outage = new PrimaryOutage(_clock);
        return (new FallbackSongSearch(p, f, outage, TimeSpan.FromMilliseconds(100)), p, f, outage);
    }

    private static Func<CancellationToken, Task<IReadOnlyList<SongSearchHit>?>> Answers(IReadOnlyList<SongSearchHit>? hits)
        => _ => Task.FromResult(hits);

    [Fact]
    public async Task Deezers_answer_is_used_and_itunes_is_never_asked()
    {
        var (search, _, fallback, _) = Build(Answers(DeezerHits));

        Assert.Same(DeezerHits, await search.SearchAsync("creep", null));
        Assert.Equal(0, fallback.Calls);
    }

    [Fact]
    public async Task No_matches_on_deezer_is_an_answer_not_a_reason_to_ask_itunes()
    {
        // Asking iTunes too would double the calls for every miss, against a ~20-a-minute limit.
        var (search, _, fallback, _) = Build(Answers([]));

        Assert.Empty((await search.SearchAsync("zzqx", null))!);
        Assert.Equal(0, fallback.Calls);
    }

    [Fact]
    public async Task Deezer_failing_hands_the_search_to_itunes()
    {
        var (search, _, _, _) = Build(Answers(null));

        Assert.Same(ITunesHits, await search.SearchAsync("creep", null));
    }

    [Fact]
    public async Task Deezer_hanging_past_the_timeout_hands_the_search_to_itunes()
    {
        // A shutdown might hang instead of refusing; the user shouldn't wait out a 100 s HttpClient timeout.
        var (search, _, _, _) = Build(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return DeezerHits;
        });

        Assert.Same(ITunesHits, await search.SearchAsync("creep", null));
    }

    [Fact]
    public async Task After_deezer_fails_it_rests_and_itunes_answers_directly()
    {
        var (search, primary, _, _) = Build(Answers(null));
        await search.SearchAsync("creep", null);

        await search.SearchAsync("creep r", null);
        await search.SearchAsync("creep ra", null);

        Assert.Equal(1, primary.Calls);
    }

    [Fact]
    public async Task Deezer_is_tried_again_once_the_rest_is_over()
    {
        var (search, primary, _, _) = Build(Answers(null));
        await search.SearchAsync("creep", null);

        _clock.Advance(PrimaryOutage.Rest - TimeSpan.FromSeconds(1));
        await search.SearchAsync("creep", null);
        Assert.Equal(1, primary.Calls);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await search.SearchAsync("creep", null);
        Assert.Equal(2, primary.Calls);
    }

    [Fact]
    public async Task Both_failing_is_null_and_doesnt_rest_deezer()
    {
        // Both down means the phone is offline, not that Deezer is: once back online, Deezer should be first again.
        var (search, _, _, outage) = Build(Answers(null), Answers(null));

        Assert.Null(await search.SearchAsync("creep", null));
        Assert.False(outage.IsResting);
    }

    [Fact]
    public async Task Deezer_answering_again_clears_an_outage()
    {
        var hits = (IReadOnlyList<SongSearchHit>?)null;
        var (search, _, _, outage) = Build(_ => Task.FromResult(hits));
        await search.SearchAsync("creep", null);
        Assert.True(outage.IsResting);

        _clock.Advance(PrimaryOutage.Rest);
        hits = DeezerHits;
        await search.SearchAsync("creep", null);

        Assert.False(outage.IsResting);
    }

    [Fact]
    public async Task A_newer_keystroke_cancelling_the_search_surfaces_and_doesnt_reach_itunes()
    {
        var (search, _, fallback, outage) = Build(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return DeezerHits;
        });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search.SearchAsync("creep", null, cancellationToken: cts.Token));
        Assert.Equal(0, fallback.Calls);
        Assert.False(outage.IsResting);
    }

    private sealed class FakeSearch(Func<CancellationToken, Task<IReadOnlyList<SongSearchHit>?>> answer) : ISongSearch
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<SongSearchHit>?> SearchAsync(string title, string? artist, int limit = 6, CancellationToken cancellationToken = default)
        {
            Calls++;
            return answer(cancellationToken);
        }
    }
}
