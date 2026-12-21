using KHost.Mobile.Abstractions.Clients.CoverArt;
using KHost.Mobile.Clients.Fallback;
using Xunit;

namespace KHost.Mobile.UnitTests.Clients.Fallback;

public class FallbackCoverArtLookupTests
{
    private readonly ManualClock _clock = new();

    private static Func<Task<string?>> Finds(string? url) => () => Task.FromResult(url);

    private static Func<Task<string?>> Fails(string message) => () => Task.FromException<string?>(new CoverArtLookupException(message));

    private (FallbackCoverArtLookup Lookup, FakeLookup Primary, FakeLookup Fallback, PrimaryOutage Outage) Build(
        Func<Task<string?>> primary, Func<Task<string?>> fallback)
    {
        var p = new FakeLookup(primary);
        var f = new FakeLookup(fallback);
        var outage = new PrimaryOutage(_clock);
        return (new FallbackCoverArtLookup(p, f, outage), p, f, outage);
    }

    [Fact]
    public async Task Deezers_cover_is_used_and_musicbrainz_is_never_asked()
    {
        var (lookup, _, fallback, _) = Build(Finds("https://deezer.test/a.jpg"), Finds("https://caa.test/a.jpg"));

        Assert.Equal("https://deezer.test/a.jpg", await lookup.FindCoverArtUrlAsync("Creep", "Radiohead"));
        Assert.Equal(0, fallback.Calls);
    }

    [Fact]
    public async Task No_cover_on_deezer_asks_musicbrainz()
    {
        // Covers gaps, not just outages: the lookup is one-shot and in the background, so the extra call is cheap.
        var (lookup, _, _, outage) = Build(Finds(null), Finds("https://caa.test/a.jpg"));

        Assert.Equal("https://caa.test/a.jpg", await lookup.FindCoverArtUrlAsync("Creep", "Radiohead"));
        Assert.False(outage.IsResting);   // a "no cover" isn't evidence Deezer is down
    }

    [Fact]
    public async Task Deezer_failing_asks_musicbrainz_and_rests_deezer()
    {
        var (lookup, _, _, outage) = Build(Fails("Deezer down"), Finds("https://caa.test/a.jpg"));

        Assert.Equal("https://caa.test/a.jpg", await lookup.FindCoverArtUrlAsync("Creep", "Radiohead"));
        Assert.True(outage.IsResting);
    }

    [Fact]
    public async Task Deezer_failing_and_musicbrainz_finding_nothing_is_a_settled_no()
    {
        // MusicBrainz answered, so the song is done: retrying would only re-ask a Deezer that's going away.
        var (lookup, _, _, _) = Build(Fails("Deezer down"), Finds(null));

        Assert.Null(await lookup.FindCoverArtUrlAsync("Creep", "Radiohead"));
    }

    [Fact]
    public async Task Both_failing_throws_so_the_song_is_retried_later()
    {
        var (lookup, _, _, outage) = Build(Fails("Deezer down"), Fails("MusicBrainz busy"));

        var ex = await Assert.ThrowsAsync<CoverArtLookupException>(() => lookup.FindCoverArtUrlAsync("Creep", "Radiohead"));
        Assert.Equal("MusicBrainz busy", ex.Message);
        Assert.False(outage.IsResting);   // likely offline, not a Deezer outage
    }

    [Fact]
    public async Task While_deezer_rests_musicbrainz_is_asked_directly()
    {
        var (lookup, primary, _, outage) = Build(Finds("https://deezer.test/a.jpg"), Finds("https://caa.test/a.jpg"));
        outage.Failed();   // e.g. search just saw Deezer fail

        Assert.Equal("https://caa.test/a.jpg", await lookup.FindCoverArtUrlAsync("Creep", "Radiohead"));
        Assert.Equal(0, primary.Calls);
    }

    [Theory]
    [InlineData("", "Radiohead")]
    [InlineData("Creep", " ")]
    public async Task A_blank_title_or_artist_asks_nobody(string title, string artist)
    {
        var (lookup, primary, fallback, _) = Build(Finds("x"), Finds("y"));

        Assert.Null(await lookup.FindCoverArtUrlAsync(title, artist));
        Assert.Equal(0, primary.Calls + fallback.Calls);
    }

    private sealed class FakeLookup(Func<Task<string?>> answer) : ICoverArtLookup
    {
        public int Calls { get; private set; }

        public Task<string?> FindCoverArtUrlAsync(string title, string artist, CancellationToken cancellationToken = default)
        {
            Calls++;
            return answer();
        }
    }
}
