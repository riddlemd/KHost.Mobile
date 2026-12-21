using System.Net;
using System.Text;
using KHost.Mobile.Abstractions.Clients.CoverArt;
using KHost.Mobile.Clients.MusicBrainz;
using Xunit;

namespace KHost.Mobile.UnitTests.Clients.MusicBrainz;

public class MusicBrainzCoverArtLookupTests
{
    private const string OneAlbum = """
        { "recordings": [ { "title": "Mr. Brightside", "artist-credit": [ { "name": "The Killers" } ], "releases": [
          { "status": "Official", "date": "2004", "release-group": { "id": "hot-fuss", "primary-type": "Album" } },
          { "status": "Official", "date": "2003", "release-group": { "id": "the-single", "primary-type": "Single" } } ] } ] }
        """;

    private const string Front = """{ "images": [ { "front": true, "image": "http://caa.test/a.jpg", "thumbnails": { "500": "http://caa.test/a-500.jpg" } } ] }""";

    private static MusicBrainzCoverArtLookup Lookup(HttpMessageHandler handler)
        => new(new HttpClient(handler), new MusicBrainzThrottle(TimeSpan.Zero));

    [Fact]
    public async Task Searches_official_recordings_by_title_and_artist_then_reads_the_albums_cover()
    {
        var handler = new RouteHandler()
            .On("musicbrainz.org", HttpStatusCode.OK, OneAlbum)
            .On("release-group/hot-fuss", HttpStatusCode.OK, Front);

        var url = await Lookup(handler).FindCoverArtUrlAsync("Mr. Brightside", "The Killers");

        Assert.Equal("https://caa.test/a-500.jpg", url);
        var search = Uri.UnescapeDataString(handler.Requests[0].RequestUri!.Query);
        Assert.Contains("recording:\"Mr. Brightside\" AND artist:\"The Killers\" AND status:official", search);
        Assert.Contains("fmt=json", search);
    }

    [Fact]
    public async Task Tries_the_next_album_when_one_has_no_cover_uploaded()
    {
        var handler = new RouteHandler()
            .On("musicbrainz.org", HttpStatusCode.OK, OneAlbum)
            .On("release-group/hot-fuss", HttpStatusCode.NotFound)
            .On("release-group/the-single", HttpStatusCode.OK, Front);

        Assert.Equal("https://caa.test/a-500.jpg", await Lookup(handler).FindCoverArtUrlAsync("Mr. Brightside", "The Killers"));
    }

    [Fact]
    public async Task No_cover_on_any_album_is_null_not_a_failure()
    {
        var handler = new RouteHandler()
            .On("musicbrainz.org", HttpStatusCode.OK, OneAlbum)
            .On("coverartarchive.org", HttpStatusCode.NotFound);

        Assert.Null(await Lookup(handler).FindCoverArtUrlAsync("Mr. Brightside", "The Killers"));
    }

    [Fact]
    public async Task No_matching_recording_is_null_without_asking_the_archive()
    {
        var handler = new RouteHandler().On("musicbrainz.org", HttpStatusCode.OK, """{ "recordings": [] }""");

        Assert.Null(await Lookup(handler).FindCoverArtUrlAsync("Mr. Brightside", "The Killers"));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Escapes_quotes_so_a_title_cant_break_out_of_its_phrase()
    {
        var handler = new RouteHandler().On("musicbrainz.org", HttpStatusCode.OK, """{ "recordings": [] }""");

        await Lookup(handler).FindCoverArtUrlAsync("The \"Real\" Slim Shady", "Eminem");

        Assert.Contains("recording:\"The \\\"Real\\\" Slim Shady\"", Uri.UnescapeDataString(handler.Requests[0].RequestUri!.Query));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]   // MusicBrainz's rate-limit answer
    [InlineData((HttpStatusCode)429)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_search_failure_throws_so_the_song_is_retried_later(HttpStatusCode status)
    {
        var handler = new RouteHandler().On("musicbrainz.org", status);

        await Assert.ThrowsAsync<CoverArtLookupException>(() => Lookup(handler).FindCoverArtUrlAsync("Mr. Brightside", "The Killers"));
    }

    [Fact]
    public async Task A_busy_musicbrainz_is_asked_once_more_before_giving_up()
    {
        // It sheds load even from clients under the limit; one retry saves the song a trip to a later session.
        var handler = new RouteHandler()
            .Once("musicbrainz.org", HttpStatusCode.ServiceUnavailable)
            .On("musicbrainz.org", HttpStatusCode.OK, OneAlbum)
            .On("release-group/hot-fuss", HttpStatusCode.OK, Front);

        Assert.Equal("https://caa.test/a-500.jpg", await Lookup(handler).FindCoverArtUrlAsync("Mr. Brightside", "The Killers"));
        Assert.Equal(2, handler.Requests.Count(r => r.RequestUri!.Host == "musicbrainz.org"));
    }

    [Fact]
    public async Task A_busy_archive_throws_so_the_song_is_retried_later()
    {
        var handler = new RouteHandler()
            .On("musicbrainz.org", HttpStatusCode.OK, OneAlbum)
            .On("coverartarchive.org", HttpStatusCode.ServiceUnavailable);

        await Assert.ThrowsAsync<CoverArtLookupException>(() => Lookup(handler).FindCoverArtUrlAsync("Mr. Brightside", "The Killers"));
    }

    [Fact]
    public async Task Being_offline_throws_the_capabilitys_exception()
        => await Assert.ThrowsAsync<CoverArtLookupException>(() =>
            Lookup(new ThrowingHandler(new HttpRequestException("offline"))).FindCoverArtUrlAsync("Mr. Brightside", "The Killers"));

    [Fact]
    public async Task The_callers_cancellation_still_surfaces()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Lookup(new ThrowingHandler(new TaskCanceledException())).FindCoverArtUrlAsync("Mr. Brightside", "The Killers", cts.Token));
    }

    [Theory]
    [InlineData("", "The Killers")]
    [InlineData("Mr. Brightside", " ")]
    public async Task A_blank_title_or_artist_is_null_without_a_request(string title, string artist)
    {
        var handler = new RouteHandler();

        Assert.Null(await Lookup(handler).FindCoverArtUrlAsync(title, artist));
        Assert.Empty(handler.Requests);
    }

    // Answers by the first registered fragment the URL contains; anything unmatched is a 404.
    private sealed class RouteHandler : HttpMessageHandler
    {
        private readonly List<(string Fragment, HttpStatusCode Status, string Body, bool Once)> _routes = [];

        public List<HttpRequestMessage> Requests { get; } = [];

        public RouteHandler On(string fragment, HttpStatusCode status, string body = "")
        {
            _routes.Add((fragment, status, body, false));
            return this;
        }

        // Answers the first matching request only, then steps aside for the next route.
        public RouteHandler Once(string fragment, HttpStatusCode status, string body = "")
        {
            _routes.Add((fragment, status, body, true));
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add(request);
            var url = request.RequestUri!.AbsoluteUri;
            var index = _routes.FindIndex(r => url.Contains(r.Fragment, StringComparison.Ordinal));
            var (status, body) = index < 0 ? (HttpStatusCode.NotFound, "") : (_routes[index].Status, _routes[index].Body);
            if (index >= 0 && _routes[index].Once)
                _routes.RemoveAt(index);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
