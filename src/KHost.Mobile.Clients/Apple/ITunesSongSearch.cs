using KHost.Mobile.Abstractions.Clients.Metadata;
using KHost.Mobile.Abstractions.Clients.Search;
using KHost.Mobile.Clients.Matching;

namespace KHost.Mobile.Clients.Apple;

/// <inheritdoc />
/// <remarks>
/// The keyless iTunes Search API, used only as the FALLBACK behind Deezer (see <c>FallbackSongSearch</c>). It copes
/// with typos and half-typed titles nearly as well ("hotel californa", "mr brightsid" both land), but allows only
/// ~20 requests a minute, so it's no good as the main type-ahead source. A rate-limited reply (403/429) is "no search".
/// </remarks>
internal sealed class ITunesSongSearch(HttpClient httpClient, ILookupOptions? options = null) : ISongSearch
{
    private readonly ILookupOptions _options = options ?? new DefaultLookupOptions();

    public async Task<IReadOnlyList<SongSearchHit>?> SearchAsync(
        string title, string? artist, int limit = 6, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length < MinimumQueryLength)
            return [];

        // Normalised like the metadata lookup: iTunes' fuzzy matching stumbles on punctuation in the term.
        var term = $"{SearchText(artist)} {SearchText(title)}".Trim();
        var region = string.IsNullOrWhiteSpace(_options.CatalogueRegion) ? "US" : _options.CatalogueRegion;
        var url = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(term)}&entity=song&limit=25"
                  + $"&country={Uri.EscapeDataString(region)}";
        try
        {
            using var response = await httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ITunesSongSearchParser.Parse(json, limit);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    /// <summary>Same floor as the Deezer search, so a switch to the fallback never changes when suggestions start.</summary>
    internal const int MinimumQueryLength = 2;

    private static string SearchText(string? value)
        => TrackTextNormalizer.Normalize(value) is { Length: > 0 } normalized ? normalized : value?.Trim() ?? "";
}
