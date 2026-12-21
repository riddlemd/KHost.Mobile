using System.Text.Json;
using KHost.Mobile.Abstractions.Clients.Search;
using KHost.Mobile.Clients.Matching;
using KHost.Mobile.Common.Json;

namespace KHost.Mobile.Clients.Deezer;

/// <summary>
/// Turns a Deezer <c>/search</c> reply into the short, tidy list the Add-a-song panel shows. Pure — no network.
/// This class only reads Deezer's JSON; dropping covers and folding versions is <see cref="SongHitFolder"/>'s job,
/// shared with the iTunes fallback so both catalogues' results look the same.
/// </summary>
internal static class DeezerSongSearchParser
{
    /// <summary>The name the panel credits for these results.</summary>
    public const string Source = "Deezer";

    public static IReadOnlyList<SongSearchHit>? Parse(string json, int limit)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return null; }

        using (doc)
        {
            // Deezer reports quota and other faults as a 200 with an "error" object: that's "couldn't search".
            if (doc.RootElement.TryGetProperty("error", out _))
                return null;
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return null;

            // Materialised before the document is disposed: Fold enumerates lazily otherwise.
            var rows = data.EnumerateArray().Select(item =>
            {
                var album = item.Prop("album");
                return new SongCandidate(item.Str("title"), item.Prop("artist").Str("name"), album.Str("title"),
                    CoverUrl(album, "cover_big", "cover_xl", "cover_medium"), CoverUrl(album, "cover_medium", "cover_small", "cover_big"));
            }).ToList();
            return SongHitFolder.Fold(rows, limit, Source);
        }
    }

    // The kept cover is cover_big (500 px), what the cover-art lookup stores, so a picked song's card looks the same
    // as an enriched one. The row thumbnail is cover_medium (250 px): sharp at 40 px on a 3× screen, a tenth the bytes.
    private static string? CoverUrl(JsonElement album, params string[] preference)
    {
        foreach (var field in preference.Append("cover"))
            if (album.Str(field) is { Length: > 0 } url)
                return url;
        return null;
    }
}
