using System.Text.Json;
using KHost.Mobile.Abstractions.Clients.Search;
using KHost.Mobile.Clients.Matching;
using KHost.Mobile.Common.Json;

namespace KHost.Mobile.Clients.Apple;

/// <summary>
/// Turns an iTunes Search API reply (<c>{ "results": [ { trackName, artistName, collectionName, artworkUrl100 } ] }</c>)
/// into the Add-a-song panel's list. Pure — no network. Tidying is <see cref="SongHitFolder"/>'s, the same rules the
/// Deezer results get, so a fallback answer looks like the usual one.
/// </summary>
internal static class ITunesSongSearchParser
{
    /// <summary>The name the panel credits for these results.</summary>
    public const string Source = "iTunes";

    public static IReadOnlyList<SongSearchHit>? Parse(string json, int limit)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return null; }

        using (doc)
        {
            if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
                return null;

            var rows = results.EnumerateArray()
                .Where(r => r.Str("kind") is null or "song")   // entity=song should guarantee it; a music video slipping in isn't a song to add
                .Select(r =>
                {
                    var art = r.Str("artworkUrl100");
                    return new SongCandidate(r.Str("trackName"), r.Str("artistName"), r.Str("collectionName"),
                        Resize(art, "300x300"), Resize(art, "200x200"));
                })
                .ToList();
            return SongHitFolder.Fold(rows, limit, Source);
        }
    }

    // artworkUrl100 is ".../100x100bb.jpg" and the size is just path text. 300 px is what the metadata lookup keeps,
    // so a picked song's card matches an enriched one; 200 px is plenty for a 40 px row thumbnail on a 3× screen.
    private static string? Resize(string? url, string size)
        => string.IsNullOrEmpty(url) ? null : url.Replace("100x100", size, StringComparison.Ordinal);
}
