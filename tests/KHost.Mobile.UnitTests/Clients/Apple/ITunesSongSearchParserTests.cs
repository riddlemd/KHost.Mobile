using KHost.Mobile.Clients.Apple;
using Xunit;

namespace KHost.Mobile.UnitTests.Clients.Apple;

// The fixture is a real iTunes reply (captured 2026-12-21, artwork URLs replaced) for "dont stop belie", so the
// shared tidy-up rules are tested against what the fallback catalogue really returns.
public class ITunesSongSearchParserTests
{
    // Journey four times (2024 remaster, live, re-recorded, The Essential Journey, 2022 remaster), plus Glee, the
    // Rock of Ages cast, two lesser-known recordings and a "Rockabye Baby!" lullaby album.
    private const string DontStopBelie = @"{""resultCount"": 10, ""results"": [{""kind"": ""song"", ""trackName"": ""Don't Stop Believin' (2024 Remaster)"", ""artistName"": ""Journey"", ""collectionName"": ""Greatest Hits (2024 Remaster)"", ""artworkUrl100"": ""https://is1.test/0/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin' (Live In Houston, 1981)"", ""artistName"": ""Journey"", ""collectionName"": ""Live In Houston 1981: Escape Tour (Remastered)"", ""artworkUrl100"": ""https://is1.test/1/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin' (Re-Recorded)"", ""artistName"": ""Journey"", ""collectionName"": ""Revelation"", ""artworkUrl100"": ""https://is1.test/2/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin'"", ""artistName"": ""Glee Cast"", ""collectionName"": ""Glee: The Music, Volume 1"", ""artworkUrl100"": ""https://is1.test/3/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin'"", ""artistName"": ""Julianne Hough, Diego Boneta, Tom Cruise, Alec Baldwin, Russell Brand & Mary J. Blige"", ""collectionName"": ""Rock of Ages (Original Motion Picture Soundtrack)"", ""artworkUrl100"": ""https://is1.test/4/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin'"", ""artistName"": ""The Whiskey Brothers"", ""collectionName"": ""On My Way"", ""artworkUrl100"": ""https://is1.test/5/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin'"", ""artistName"": ""Journey"", ""collectionName"": ""The Essential Journey"", ""artworkUrl100"": ""https://is1.test/6/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin'"", ""artistName"": ""Josh Fawaz"", ""collectionName"": ""Dance Like Everyone's Watching"", ""artworkUrl100"": ""https://is1.test/7/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin'  (2022 Remaster)"", ""artistName"": ""Journey"", ""collectionName"": ""Escape (2022 Remaster)"", ""artworkUrl100"": ""https://is1.test/8/100x100bb.jpg""}, {""kind"": ""song"", ""trackName"": ""Don't Stop Believin'"", ""artistName"": ""Rockabye Baby!"", ""collectionName"": ""Lullaby Renditions of Journey"", ""artworkUrl100"": ""https://is1.test/9/100x100bb.jpg""}]}";

    [Fact]
    public void Folds_journeys_versions_into_one_hit_shown_by_its_plain_title()
    {
        var hits = ITunesSongSearchParser.Parse(DontStopBelie, 6)!;

        var journey = Assert.Single(hits, h => h.Artist == "Journey");
        Assert.Equal("Don't Stop Believin'", journey.Title);
        Assert.Equal(4, journey.OtherVersions);
        Assert.Equal("The Essential Journey", journey.Album);   // the plain-titled version represents the song
    }

    [Fact]
    public void Keeps_the_catalogues_rank_order()
        => Assert.Equal("Journey", ITunesSongSearchParser.Parse(DontStopBelie, 6)![0].Artist);

    [Fact]
    public void Credits_itunes_on_every_hit()
        => Assert.All(ITunesSongSearchParser.Parse(DontStopBelie, 6)!, h => Assert.Equal("iTunes", h.Source));

    [Fact]
    public void Keeps_a_300px_cover_and_a_200px_thumbnail()
    {
        var hit = ITunesSongSearchParser.Parse(DontStopBelie, 6)![0];

        Assert.EndsWith("/300x300bb.jpg", hit.ArtworkUrl);
        Assert.EndsWith("/200x200bb.jpg", hit.ThumbnailUrl);
    }

    [Fact]
    public void Honours_the_limit()
        => Assert.Equal(2, ITunesSongSearchParser.Parse(DontStopBelie, 2)!.Count);

    [Fact]
    public void Skips_anything_that_isnt_a_song()
    {
        const string json = """{ "results": [ { "kind": "music-video", "trackName": "Creep", "artistName": "Radiohead" }, { "kind": "song", "trackName": "Creep", "artistName": "Radiohead" } ] }""";

        Assert.Equal(0, Assert.Single(ITunesSongSearchParser.Parse(json, 6)!).OtherVersions);
    }

    [Fact]
    public void No_results_is_an_empty_list_not_a_failure()
        => Assert.Empty(ITunesSongSearchParser.Parse("""{ "resultCount": 0, "results": [] }""", 6)!);

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{ "errorMessage": "Invalid value(s) for key(s): [term]" }""")]
    public void An_unusable_reply_is_a_failure(string json)
        => Assert.Null(ITunesSongSearchParser.Parse(json, 6));
}
