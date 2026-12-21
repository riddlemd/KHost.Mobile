using KHost.Mobile.Abstractions.Clients.Search;

namespace KHost.Mobile.Clients.Fallback;

/// <inheritdoc />
/// <remarks>
/// Deezer first, iTunes when Deezer can't answer, so search keeps working through a Deezer outage and past its
/// announced end of keyless access (January 2027) without anyone noticing. "Can't answer" means
/// <c>null</c> (offline, refused, an error reply) or slower than <see cref="DefaultPrimaryTimeout"/>. An empty list is a
/// real answer and is returned as-is: asking iTunes too would double the calls for every typo-free miss.
/// <para>While <see cref="PrimaryOutage"/> says Deezer is resting, the fallback is asked directly.</para>
/// </remarks>
internal sealed class FallbackSongSearch(
    ISongSearch primary, ISongSearch fallback, PrimaryOutage outage, TimeSpan? primaryTimeout = null) : ISongSearch
{
    /// <summary>
    /// How long Deezer gets before the fallback is asked, unless a test passes its own. It normally answers in
    /// ~0.3 s; a shutdown might hang rather than refuse, and a suggestion list that waits out the HttpClient's 100 s
    /// default is as good as broken.
    /// </summary>
    internal static readonly TimeSpan DefaultPrimaryTimeout = TimeSpan.FromSeconds(3);

    private readonly TimeSpan _primaryTimeout = primaryTimeout ?? DefaultPrimaryTimeout;

    public async Task<IReadOnlyList<SongSearchHit>?> SearchAsync(
        string title, string? artist, int limit = 6, CancellationToken cancellationToken = default)
    {
        if (!outage.IsResting)
        {
            var hits = await AskPrimaryAsync(title, artist, limit, cancellationToken).ConfigureAwait(false);
            if (hits is not null)
            {
                outage.Recovered();
                return hits;
            }
        }

        var fallbackHits = await fallback.SearchAsync(title, artist, limit, cancellationToken).ConfigureAwait(false);
        if (fallbackHits is not null && !outage.IsResting)
            outage.Failed();   // Deezer failed where iTunes didn't: that's Deezer, not the connection
        return fallbackHits;
    }

    private async Task<IReadOnlyList<SongSearchHit>?> AskPrimaryAsync(
        string title, string? artist, int limit, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_primaryTimeout);
        try
        {
            return await primary.SearchAsync(title, artist, limit, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;   // our timeout, not a newer keystroke: treat as "Deezer couldn't answer"
        }
    }
}
