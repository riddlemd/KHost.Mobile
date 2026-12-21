using System.Text.RegularExpressions;
using KHost.Mobile.Abstractions.Clients.Search;

namespace KHost.Mobile.Clients.Matching;

/// <summary>One raw catalogue row, before <see cref="SongHitFolder"/> tidies it into a <see cref="SongSearchHit"/>.</summary>
/// <param name="RawTitle">The title exactly as the catalogue spells it, asides and all.</param>
/// <param name="Artist">The performing artist as the catalogue names it.</param>
/// <param name="Album">The release this row comes from, or null.</param>
/// <param name="ArtworkUrl">The cover to keep on the song once it's added, or null.</param>
/// <param name="ThumbnailUrl">The cover small enough for a list row, or null.</param>
internal sealed record SongCandidate(string? RawTitle, string? Artist, string? Album, string? ArtworkUrl, string? ThumbnailUrl);

/// <summary>
/// Turns a catalogue's ranked rows into the short, tidy list the Add-a-song panel shows. Pure — no network, no
/// vendor. Catalogues return every release of a hit song separately (original, "(2024 Remaster)", eight live BBC
/// sessions) plus tribute covers, so the raw top ten is often one song ten times. Three rules make it a list of songs:
/// <list type="number">
/// <item>Drop covers and karaoke/tribute releases ("(Cover of Journey)", "80's Greatest Hits").</item>
/// <item>Fold versions of one song together, keyed on the normalised title + artist; the count rides along.</item>
/// <item>Show the plainest version — one whose title had no aside — when the fold has one.</item>
/// </list>
/// Shared so a fallback catalogue's results look exactly like the usual one's.
/// </summary>
internal static partial class SongHitFolder
{
    // A title aside that marks a cover, not the artist's own recording.
    [GeneratedRegex(@"\b(cover of|karaoke|made famous by|originally performed|in the style of|as made famous|tribute to)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CoverTitle();

    // An artist name that is a karaoke label or an anonymous compilation act rather than a performer.
    [GeneratedRegex(@"\b(karaoke|tribute|greatest hits|hits of the|backing track|sing-?along|cover band|in the style)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CoverArtist();

    // "(feat. Amy Winehouse)" / "[ft. X]" / "(with X)" in a title — moved onto the artist line.
    [GeneratedRegex(@"[\(\[](?:feat\.?|ft\.?|featuring|with)\s+([^\)\]]+)[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex Featuring();

    // " - Remastered 2011", " - Live", " - Radio Edit": a dash-suffix that names a version rather than the song.
    [GeneratedRegex(@"\s+-\s+.*\b(remaster(ed)?|live|version|edit|mix|mono|stereo|demo|acoustic|re-?recorded|single)\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex VersionSuffix();

    /// <summary>
    /// Up to <paramref name="limit"/> distinct songs from <paramref name="rows"/>, in the catalogue's rank order,
    /// each credited to <paramref name="source"/>.
    /// </summary>
    public static IReadOnlyList<SongSearchHit> Fold(IEnumerable<SongCandidate> rows, int limit, string source)
    {
        var groups = new List<Group>();
        var byKey = new Dictionary<string, Group>();
        foreach (var row in rows)
        {
            var rawTitle = row.RawTitle;
            var artist = row.Artist;
            if (string.IsNullOrWhiteSpace(rawTitle) || string.IsNullOrWhiteSpace(artist))
                continue;
            if (CoverTitle().IsMatch(rawTitle) || CoverArtist().IsMatch(artist))
                continue;

            var key = TrackTextNormalizer.Normalize(rawTitle) + "|" + TrackTextNormalizer.Normalize(artist);
            if (key.StartsWith('|'))
                continue;   // a title that was nothing but an aside

            var feat = Featuring().Match(rawTitle);
            var shownArtist = feat.Success ? $"{artist.Trim()} ft. {feat.Groups[1].Value.Trim()}" : artist.Trim();
            var shownTitle = VersionSuffix().Replace(TrackTextNormalizer.StripAsides(rawTitle), "").Trim();
            var plain = shownTitle == rawTitle.Trim();
            var hit = new SongSearchHit(shownTitle, shownArtist, row.Album, row.ArtworkUrl, row.ThumbnailUrl, 0, source);

            if (byKey.TryGetValue(key, out var group))
            {
                group.Count++;
                if (plain && !group.Plain)
                {
                    group.Hit = hit;   // the plainest version represents the song; it keeps its rank slot
                    group.Plain = true;
                }
                continue;
            }

            group = new Group { Hit = hit, Plain = plain, Count = 1 };
            byKey[key] = group;
            groups.Add(group);
        }

        return groups
            .Take(Math.Max(0, limit))
            .Select(g => g.Hit with { OtherVersions = g.Count - 1 })
            .ToList();
    }

    private sealed class Group
    {
        public required SongSearchHit Hit { get; set; }
        public bool Plain { get; set; }
        public int Count { get; set; }
    }
}
