using System.Net;
using KHost.Mobile.Abstractions.Clients.Metadata;
using KHost.Mobile.Clients.Apple;
using Xunit;

namespace KHost.Mobile.UnitTests.Clients.Apple;

public class ITunesSongSearchTests
{
    private const string OneHit = """{ "results": [ { "kind": "song", "trackName": "Creep", "artistName": "Radiohead", "collectionName": "Pablo Honey" } ] }""";

    private static ITunesSongSearch Search(HttpMessageHandler handler, ILookupOptions? options = null) => new(new HttpClient(handler), options);

    [Fact]
    public void Starts_suggesting_at_the_same_length_as_deezer()
        // Switching to the fallback must not change when the list appears under the title field.
        => Assert.Equal(global::KHost.Mobile.Clients.Deezer.DeezerSongSearch.MinimumQueryLength, ITunesSongSearch.MinimumQueryLength);

    [Fact]
    public async Task Searches_songs_with_artist_then_title_without_punctuation()
    {
        var handler = new StubHandler(HttpStatusCode.OK, OneHit);

        await Search(handler).SearchAsync("Dear Maria, Count Me In", "All Time Low");

        var url = handler.LastRequest!.RequestUri!.AbsoluteUri;
        Assert.StartsWith("https://itunes.apple.com/search?", url);
        Assert.Contains("term=all%20time%20low%20dear%20maria%20count%20me%20in&", url);
        Assert.Contains("entity=song", url);
        Assert.Contains("country=US", url);
    }

    [Fact]
    public async Task Searches_the_users_catalogue_region()
    {
        var handler = new StubHandler(HttpStatusCode.OK, OneHit);

        await Search(handler, new Region("GB")).SearchAsync("creep", null);

        Assert.Contains("country=GB", handler.LastRequest!.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Returns_the_parsed_hits()
        => Assert.Equal("Creep", Assert.Single((await Search(new StubHandler(HttpStatusCode.OK, OneHit)).SearchAsync("creep", null))!).Title);

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    public async Task A_too_short_title_is_an_empty_result_without_a_request(string title)
    {
        var handler = new StubHandler(HttpStatusCode.OK, OneHit);

        Assert.Empty((await Search(handler).SearchAsync(title, "Radiohead"))!);
        Assert.Null(handler.LastRequest);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]   // iTunes' rate-limit answer
    [InlineData((HttpStatusCode)429)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task An_http_failure_is_null(HttpStatusCode status)
        => Assert.Null(await Search(new StubHandler(status)).SearchAsync("creep", null));

    [Fact]
    public async Task Being_offline_is_null()
        => Assert.Null(await Search(new ThrowingHandler(new HttpRequestException("offline"))).SearchAsync("creep", null));

    [Fact]
    public async Task The_callers_cancellation_still_surfaces()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Search(new ThrowingHandler(new TaskCanceledException())).SearchAsync("creep", null, cancellationToken: cts.Token));
    }

    private sealed class Region(string code) : ILookupOptions
    {
        public string CatalogueRegion => code;
    }
}
