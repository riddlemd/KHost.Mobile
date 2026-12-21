using System.Net;
using KHost.Mobile.Abstractions.Clients.CoverArt;

namespace KHost.Mobile.Clients.MusicBrainz;

/// <inheritdoc />
/// <remarks>
/// MusicBrainz (keyless, crowd-edited) finds which albums the song is on; the Cover Art Archive, its sister
/// project, holds the covers. Used only behind Deezer (see <c>FallbackCoverArtLookup</c>). Costs one MusicBrainz
/// search plus up to <see cref="MusicBrainzCoverArtParser.MaxCandidates"/> archive listings, because not every
/// album has a cover uploaded.
/// <para>MusicBrainz requires a descriptive User-Agent (set at registration) and one request a second
/// (<see cref="MusicBrainzThrottle"/>); a 503 is its rate-limit answer, retried once after a back-off and then
/// reported as a failure so the song is retried another time. The archive isn't rate-limited, so it skips the
/// throttle.</para>
/// </remarks>
internal sealed class MusicBrainzCoverArtLookup(HttpClient httpClient, MusicBrainzThrottle throttle) : ICoverArtLookup
{
    public async Task<string?> FindCoverArtUrlAsync(string title, string artist, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist))
            return null;

        // Filtering official releases server-side keeps bootlegs from crowding the 25 results; the album kind is
        // picked client-side (see the parser) because the query language can't express "prefer".
        var query = $"recording:\"{Phrase(title)}\" AND artist:\"{Phrase(artist)}\" AND status:official";
        var searchUrl = $"https://musicbrainz.org/ws/2/recording?query={Uri.EscapeDataString(query)}&fmt=json&limit=25";

        await throttle.WaitTurnAsync(cancellationToken).ConfigureAwait(false);
        var (json, busy) = await GetAsync(searchUrl, "MusicBrainz", cancellationToken).ConfigureAwait(false);
        if (busy)
        {
            // One patient retry: MusicBrainz sheds load even from a client under its limit, and giving up here
            // would push the song's cover to a later session.
            await throttle.BackOffAsync(cancellationToken).ConfigureAwait(false);
            (json, busy) = await GetAsync(searchUrl, "MusicBrainz", cancellationToken).ConfigureAwait(false);
            if (busy)
                throw Busy("MusicBrainz");
        }
        if (json is null)
            return null;

        foreach (var group in MusicBrainzCoverArtParser.ReleaseGroups(json, title, artist))
        {
            var (listing, archiveBusy) = await GetAsync($"https://coverartarchive.org/release-group/{group}", "the Cover Art Archive",
                cancellationToken).ConfigureAwait(false);
            if (archiveBusy)
                throw Busy("The Cover Art Archive");
            if (listing is not null && MusicBrainzCoverArtParser.FrontCover(listing) is { } url)
                return url;
        }
        return null;
    }

    // Body text, or null for a 404 (no such entity / no art uploaded — a "no", not a failure); Busy for a
    // rate-limit answer, so the caller can choose to retry. Anything else that isn't a success throws, so the song
    // is retried another time rather than recorded as a miss.
    private async Task<(string? Body, bool Busy)> GetAsync(string url, string service, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new CoverArtLookupException($"Couldn't reach {service} for cover art.", ex);
        }

        using var _ = response;
        if (response.StatusCode == HttpStatusCode.NotFound)
            return (null, false);
        if (response.StatusCode is HttpStatusCode.ServiceUnavailable or (HttpStatusCode)429)
            return (null, true);
        if (!response.IsSuccessStatusCode)
            throw new CoverArtLookupException($"Cover-art lookup error from {service} ({(int)response.StatusCode}).");

        return (await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), false);
    }

    // Inside a Lucene phrase only the quote and the backslash are special.
    private static string Phrase(string value) => value.Trim().Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static CoverArtLookupException Busy(string service) => new($"{service} cover-art lookups are rate-limited right now.");
}
