using KHost.Mobile.Abstractions.Clients.CoverArt;

namespace KHost.Mobile.Clients.Fallback;

/// <inheritdoc />
/// <remarks>
/// Deezer first, MusicBrainz (with the Cover Art Archive) after it. MusicBrainz is asked when Deezer found no cover
/// as well as when Deezer failed: it's slower (one request a second) but it's a one-shot background lookup, and it
/// fills gaps Deezer has, not just Deezer's outages.
/// <para>Failure rules, so a song is neither retried forever nor given up on too early:</para>
/// <list type="bullet">
/// <item>Deezer failed, MusicBrainz answered (cover or "none"): that answer stands.</item>
/// <item>Both failed: rethrow the fallback's <see cref="CoverArtLookupException"/>, so the caller leaves the song
/// unflagged and tries again another time.</item>
/// </list>
/// While <see cref="PrimaryOutage"/> says Deezer is resting, MusicBrainz is asked directly.
/// </remarks>
internal sealed class FallbackCoverArtLookup(ICoverArtLookup primary, ICoverArtLookup fallback, PrimaryOutage outage)
    : ICoverArtLookup
{
    public async Task<string?> FindCoverArtUrlAsync(string title, string artist, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist))
            return null;

        var primaryFailed = false;
        if (!outage.IsResting)
        {
            try
            {
                if (await primary.FindCoverArtUrlAsync(title, artist, cancellationToken).ConfigureAwait(false) is { } url)
                {
                    outage.Recovered();
                    return url;
                }
                // "No cover" proves nothing about health: a shut-down Deezer may answer with an error body that
                // parses as "no cover", so it neither rests nor clears the outage.
            }
            catch (CoverArtLookupException)
            {
                primaryFailed = true;
            }
        }

        var found = await fallback.FindCoverArtUrlAsync(title, artist, cancellationToken).ConfigureAwait(false);
        if (primaryFailed)
            outage.Failed();   // reached only when MusicBrainz answered; a throw above skips this
        return found;
    }
}
