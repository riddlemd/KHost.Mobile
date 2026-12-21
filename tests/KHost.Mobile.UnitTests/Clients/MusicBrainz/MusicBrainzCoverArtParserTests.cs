using KHost.Mobile.Clients.MusicBrainz;
using Xunit;

namespace KHost.Mobile.UnitTests.Clients.MusicBrainz;

// Real replies (captured 2026-12-21), trimmed to a representative set of releases. MusicBrainz ranks two
// compilation-only recordings first (score 100); the studio recording with the actual album comes later.
public class MusicBrainzCoverArtParserTests
{
    private const string Title = "The Impression That I Get";
    private const string Artist = "The Mighty Mighty Bosstones";
    private const string LetsFaceIt = "019cff54-c724-3820-b428-772e1fbfa8c9";
    private const string TheImpressionSingle = "295af1a3-1713-396c-9a49-1dcba7ce3dde";

    private const string Impression = @"{""count"": 16, ""recordings"": [{""score"": 100, ""title"": ""The Impression That I Get"", ""artist-credit"": [{""name"": ""The Mighty Mighty Bosstones"", ""joinphrase"": """"}], ""releases"": [{""title"": ""Just the Hits: 90s"", ""status"": ""Official"", ""date"": ""2017"", ""release-group"": {""id"": ""c87768f1-9ab3-436e-beb1-ae7d71b4e683"", ""primary-type"": ""Album"", ""secondary-types"": [""Compilation""]}, ""artist-credit"": [{""name"": ""Various Artists"", ""joinphrase"": """"}]}]}, {""score"": 100, ""title"": ""The Impression That I Get"", ""artist-credit"": [{""name"": ""The Mighty Mighty Bosstones"", ""joinphrase"": """"}], ""releases"": [{""title"": ""The Ultimate Collection Driving Rock 100 Hits"", ""status"": ""Official"", ""date"": ""2013"", ""release-group"": {""id"": ""b35aefab-c1fc-45e2-89d6-6accbfec7f25"", ""primary-type"": ""Album"", ""secondary-types"": [""Compilation""]}, ""artist-credit"": [{""name"": ""Various Artists"", ""joinphrase"": """"}]}]}, {""score"": 99, ""title"": ""The Impression That I Get"", ""artist-credit"": [{""name"": ""The Mighty Mighty Bosstones"", ""joinphrase"": """"}], ""releases"": [{""title"": ""Now That’s What I Call Music! 5"", ""status"": ""Official"", ""date"": ""1997"", ""release-group"": {""id"": ""c37e0ae9-e5eb-4b5b-aed7-b2039916fe71"", ""primary-type"": ""Album"", ""secondary-types"": [""Compilation""]}, ""artist-credit"": [{""name"": ""Various Artists"", ""joinphrase"": """"}]}, {""title"": ""The Impression That I Get"", ""status"": ""Official"", ""date"": ""1997"", ""release-group"": {""id"": ""295af1a3-1713-396c-9a49-1dcba7ce3dde"", ""primary-type"": ""Single""}, ""artist-credit"": [{""name"": ""The Mighty Mighty Bosstones"", ""joinphrase"": """"}]}, {""title"": ""So Far - So Good"", ""status"": ""Promotion"", ""date"": ""1997"", ""release-group"": {""id"": ""b7aa66e6-d471-4fbe-ac9b-c4d387abfbd5"", ""primary-type"": ""Album"", ""secondary-types"": [""Compilation""]}, ""artist-credit"": [{""name"": ""The Mighty Mighty Bosstones"", ""joinphrase"": """"}]}, {""title"": ""Let’s Face It"", ""status"": ""Official"", ""date"": ""2023-10-13"", ""release-group"": {""id"": ""019cff54-c724-3820-b428-772e1fbfa8c9"", ""primary-type"": ""Album""}, ""artist-credit"": [{""name"": ""The Mighty Mighty Bosstones"", ""joinphrase"": """"}]}, {""title"": ""Chasing Amy"", ""status"": ""Bootleg"", ""date"": null, ""release-group"": {""id"": ""87869999-e2d0-3d0f-afee-693bf5799216"", ""primary-type"": ""Album"", ""secondary-types"": [""Soundtrack""]}, ""artist-credit"": [{""name"": ""Various Artists"", ""joinphrase"": """"}]}, {""title"": ""Safe and Sound: A Benefit in Response to the Brookline Clinic Violence"", ""status"": ""Promotion"", ""date"": ""1996"", ""release-group"": {""id"": ""85e91c76-5c03-3e5c-88c0-19c7e84c3992"", ""primary-type"": ""Album""}, ""artist-credit"": [{""name"": ""Various Artists"", ""joinphrase"": """"}]}]}]}";

    private const string LetsFaceItCovers = @"{""images"": [{""front"": true, ""back"": false, ""types"": [""Front""], ""image"": ""http://coverartarchive.org/release/e58d27fb-e833-4bdf-a742-65c5fc45648a/3374874042.jpg"", ""thumbnails"": {""250"": ""http://coverartarchive.org/release/e58d27fb-e833-4bdf-a742-65c5fc45648a/3374874042-250.jpg"", ""500"": ""http://coverartarchive.org/release/e58d27fb-e833-4bdf-a742-65c5fc45648a/3374874042-500.jpg"", ""large"": ""http://coverartarchive.org/release/e58d27fb-e833-4bdf-a742-65c5fc45648a/3374874042-500.jpg"", ""small"": ""http://coverartarchive.org/release/e58d27fb-e833-4bdf-a742-65c5fc45648a/3374874042-250.jpg""}}]}";

    [Fact]
    public void Picks_the_artists_own_studio_album_over_compilations_and_the_single()
    {
        var groups = MusicBrainzCoverArtParser.ReleaseGroups(Impression, Title, Artist);

        Assert.Equal(LetsFaceIt, groups[0]);
    }

    [Fact]
    public void Offers_only_the_album_then_the_single()
    {
        // Left out: Now That's What I Call Music (Compilation), So Far - So Good (Promotion), Chasing Amy (Bootleg
        // soundtrack), Safe and Sound (Promotion, Various Artists), two compilation-only recordings. Any of them would
        // put a stranger's cover on the card.
        var groups = MusicBrainzCoverArtParser.ReleaseGroups(Impression, Title, Artist);

        Assert.Equal([LetsFaceIt, TheImpressionSingle], groups);
    }

    [Fact]
    public void A_different_songs_recordings_dont_count()
        => Assert.Empty(MusicBrainzCoverArtParser.ReleaseGroups(Impression, "Someday I Suppose", Artist));

    [Fact]
    public void A_different_artists_recordings_dont_count()
        => Assert.Empty(MusicBrainzCoverArtParser.ReleaseGroups(Impression, Title, "Reel Big Fish"));

    [Fact]
    public void Prefers_an_album_then_ep_then_single_and_the_earliest_of_each()
    {
        const string json = """
            { "recordings": [ { "title": "Song", "artist-credit": [ { "name": "Band" } ], "releases": [
              { "status": "Official", "date": "2001", "release-group": { "id": "single", "primary-type": "Single" } },
              { "status": "Official", "date": "2010", "release-group": { "id": "late-album", "primary-type": "Album" } },
              { "status": "Official", "date": "1999-05", "release-group": { "id": "ep", "primary-type": "EP" } },
              { "status": "Official", "date": "2000-01-01", "release-group": { "id": "album", "primary-type": "Album" } },
              { "status": "Official", "release-group": { "id": "undated", "primary-type": "Album" } } ] } ] }
            """;

        Assert.Equal(["album", "late-album", "undated"], MusicBrainzCoverArtParser.ReleaseGroups(json, "Song", "Band"));
    }

    [Fact]
    public void Joins_a_multi_artist_credit_before_comparing()
    {
        const string json = """
            { "recordings": [ { "title": "Valerie", "artist-credit": [ { "name": "Mark Ronson", "joinphrase": " feat. " }, { "name": "Amy Winehouse" } ],
              "releases": [ { "status": "Official", "release-group": { "id": "version", "primary-type": "Album" } } ] } ] }
            """;

        // Normalize drops the "feat. …" tail, so the credit matches the plain lead artist the user typed.
        Assert.Equal(["version"], MusicBrainzCoverArtParser.ReleaseGroups(json, "Valerie", "Mark Ronson"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{ "error": "Invalid query" }""")]
    public void An_unusable_search_reply_is_no_albums(string json)
        => Assert.Empty(MusicBrainzCoverArtParser.ReleaseGroups(json, Title, Artist));

    [Fact]
    public void Reads_the_front_covers_500px_thumbnail_over_https()
    {
        var url = MusicBrainzCoverArtParser.FrontCover(LetsFaceItCovers);

        Assert.Equal("https://coverartarchive.org/release/e58d27fb-e833-4bdf-a742-65c5fc45648a/3374874042-500.jpg", url);
    }

    [Fact]
    public void Ignores_a_back_cover_and_takes_the_original_when_no_thumbnail_exists()
    {
        const string json = """
            { "images": [ { "front": false, "image": "http://caa.test/back.jpg", "thumbnails": { "500": "http://caa.test/back-500.jpg" } },
                          { "front": true, "image": "https://caa.test/front.jpg", "thumbnails": {} } ] }
            """;

        Assert.Equal("https://caa.test/front.jpg", MusicBrainzCoverArtParser.FrontCover(json));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{ "images": [] }""")]
    [InlineData("""{ "images": [ { "front": false, "image": "http://caa.test/back.jpg" } ] }""")]
    public void No_front_image_is_no_cover(string json)
        => Assert.Null(MusicBrainzCoverArtParser.FrontCover(json));
}
