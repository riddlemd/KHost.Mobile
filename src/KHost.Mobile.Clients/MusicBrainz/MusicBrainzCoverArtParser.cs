using System.Text.Json;
using KHost.Mobile.Clients.Matching;
using KHost.Mobile.Common.Json;

namespace KHost.Mobile.Clients.MusicBrainz;

/// <summary>
/// Reads the two replies the MusicBrainz cover lookup needs. Pure — no network.
/// <list type="number">
/// <item>A MusicBrainz <c>/ws/2/recording</c> search → the albums (release groups) the song is on, best first.</item>
/// <item>A Cover Art Archive <c>/release-group/{id}</c> listing → the front cover's URL.</item>
/// </list>
/// </summary>
/// <remarks>
/// MusicBrainz is crowd-edited and very complete, which is the problem: one song sits on dozens of releases, mostly
/// "Now That's What I Call Music" compilations, live bootlegs and soundtracks. Its relevance score ranks a 2006
/// Cologne bootleg level with the studio album. So relevance only gates which recordings count (same title, same
/// artist), and the album is chosen by kind: the artist's own official release, no secondary type (Compilation,
/// Live, Soundtrack…), Album before EP before Single, earliest first. That lands "Let's Face It" for the Bosstones'
/// "The Impression That I Get" and "Hot Fuss" for "Mr. Brightside".
/// </remarks>
internal static class MusicBrainzCoverArtParser
{
    /// <summary>How many albums are worth asking the Cover Art Archive about before giving up.</summary>
    public const int MaxCandidates = 3;

    /// <summary>
    /// Release-group ids for <paramref name="title"/> by <paramref name="artist"/>, best first, at most
    /// <see cref="MaxCandidates"/>. Empty when nothing qualifies or the reply is unusable.
    /// </summary>
    public static IReadOnlyList<string> ReleaseGroups(string json, string title, string artist)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return []; }

        using (doc)
        {
            if (!doc.RootElement.TryGetProperty("recordings", out var recordings) || recordings.ValueKind != JsonValueKind.Array)
                return [];

            var wantTitle = TrackTextNormalizer.Normalize(title);
            var wantArtist = TrackTextNormalizer.Normalize(artist);
            var candidates = new List<(string Id, int Kind, string Date)>();

            foreach (var recording in recordings.EnumerateArray())
            {
                // Normalize drops "(live)" and friends, so a live take passes here; its release's "Live"
                // secondary type is what rules it out below.
                if (TrackTextNormalizer.Normalize(recording.Str("title")) != wantTitle
                    || TrackTextNormalizer.Normalize(Credit(recording)) != wantArtist)
                    continue;
                if (!recording.TryGetProperty("releases", out var releases) || releases.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var release in releases.EnumerateArray())
                {
                    if (release.Str("status") != "Official")
                        continue;
                    // A release names its own credit only when it differs from the recording's ("Various Artists").
                    if (release.TryGetProperty("artist-credit", out _) && TrackTextNormalizer.Normalize(Credit(release)) != wantArtist)
                        continue;

                    var group = release.Prop("release-group");
                    if (group.Str("id") is not { Length: > 0 } id)
                        continue;
                    if (group.TryGetProperty("secondary-types", out var secondary)
                        && secondary.ValueKind == JsonValueKind.Array && secondary.GetArrayLength() > 0)
                        continue;

                    var kind = group.Str("primary-type") switch { "Album" => 0, "EP" => 1, "Single" => 2, _ => 3 };
                    candidates.Add((id, kind, release.Str("date") is { Length: > 0 } date ? date : "9999"));
                }
            }

            return candidates
                .OrderBy(c => c.Kind)
                .ThenBy(c => c.Date, StringComparer.Ordinal)   // ISO dates ("1997", "1997-03-11") sort as text
                .Select(c => c.Id)
                .Distinct()
                .Take(MaxCandidates)
                .ToList();
        }
    }

    /// <summary>
    /// The front cover from a Cover Art Archive listing, as an https URL: the 500 px thumbnail when there is one
    /// (the size the Deezer fallback keeps), else the archive's "large" rendition, else the original. Null when the
    /// listing has no front image or is unusable.
    /// </summary>
    public static string? FrontCover(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return null; }

        using (doc)
        {
            if (!doc.RootElement.TryGetProperty("images", out var images) || images.ValueKind != JsonValueKind.Array)
                return null;

            foreach (var image in images.EnumerateArray())
            {
                if (!image.Bool("front"))
                    continue;
                var thumbs = image.Prop("thumbnails");
                var url = thumbs.Str("500") ?? thumbs.Str("large") ?? image.Str("image");
                if (string.IsNullOrWhiteSpace(url))
                    continue;
                // The archive still hands out http:// links; Android blocks cleartext, and https serves the same file.
                return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "https://" + url[7..] : url;
            }
            return null;
        }
    }

    // An artist credit is a list of names with join phrases ("Mark Ronson" + " feat. " + "Amy Winehouse").
    private static string Credit(JsonElement owner)
    {
        if (!owner.TryGetProperty("artist-credit", out var credit) || credit.ValueKind != JsonValueKind.Array)
            return "";
        return string.Concat(credit.EnumerateArray().Select(c => (c.Str("name") ?? "") + (c.Str("joinphrase") ?? "")));
    }
}
