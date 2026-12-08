// Copyright (C) 2022  Kevin Jilissen
// Copyright (C) 2026  Uva Gopi Srinivas Kondisetty

// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.

// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.

// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Xtream.Configuration;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// Loads free channels from M3U playlists (e.g. iptv-org), grouped into the configured categories.
/// These channels are streamed directly from their own URL and never use the Xtream provider.
/// </summary>
/// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
public sealed class FreeChannelService(IHttpClientFactory httpClientFactory, ILogger<FreeChannelService> logger) : IDisposable
{
    private const int FirstId = 1_000_000_000;
    private const int FirstNumber = 9001;
    private const int NumbersPerCategory = 1000;
    private const string Languages = "https://iptv-org.github.io/iptv/languages/";
    private static readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(30);
    private static readonly Regex _attributeRegex = new("([a-zA-Z0-9-]+)=\"([^\"]*)\"", RegexOptions.Compiled);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ConcurrentDictionary<string, (DateTime FetchedAt, IReadOnlyList<FreeChannel> Channels)> _playlists = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the categories used when none are configured. Only English and Indian-language
    /// (Hindi, Telugu, Tamil) playlists are used. New categories get the next id, so existing ids never move. FREE | CRICKET keeps the id used by v0.9.38,
    /// so channels ticked there stay ticked.
    /// </summary>
    public static IReadOnlyList<FreeChannelCategory> DefaultCategories { get; } =
    [
        new FreeChannelCategory
        {
            Id = FreeChannelCategory.FirstId,
            Name = "FREE | CRICKET",
            Playlists = $"{Languages}eng.m3u\n{Languages}hin.m3u\n{Languages}tel.m3u\n{Languages}tam.m3u",
            Groups = "Sports",
            Keywords = "cricket, willow, star sports, sony sports ten, sony ten, ten sports, t sports, ptv sports, dd sports, a sports, sky sports cricket, fox cricket, supersport cricket",
        },
        new FreeChannelCategory
        {
            Id = FreeChannelCategory.FirstId + 1,
            Name = "FREE | TELUGU",
            Playlists = $"{Languages}tel.m3u",
        },
        new FreeChannelCategory
        {
            Id = FreeChannelCategory.FirstId + 2,
            Name = "FREE | KIDS",
            Playlists = $"{Languages}eng.m3u\n{Languages}hin.m3u\n{Languages}tel.m3u\n{Languages}tam.m3u",
            Groups = "Kids",
        },
        new FreeChannelCategory
        {
            Id = FreeChannelCategory.FirstId + 3,
            Name = "FREE | ENGLISH",
            Playlists = $"{Languages}eng.m3u",
            Keywords = "fx, fxx, amc, mgm, star movies, axn, animal planet, nat geo, national geographic, discovery, cnn, abc news, cbs news, nbc news, fox news, fox business, fox weather, wnyw, kttv, history, bbc news north america, bbc news south asia, bbc earth us, bbc drama us, bbc food, sky news, bloomberg tv, cnbc uk, cnbc europe, cnbc asia, al jazeera english, dw english, france 24 english, euronews english, newsmax tv, cheddar news, court tv, law & crime, comedy central (united states), e! east, bravo, mtv (united states), mtv live, paramount network, syfy, hallmark movies, top gear, espn (united states) hd, espn 2 hd, cbs sports hq, food network (united states), pbs nature, smithsonian channel, outdoor channel hd, nickelodeon (united states)",
        },
        new FreeChannelCategory
        {
            Id = FreeChannelCategory.FirstId + 4,
            Name = "FREE | TAMIL",
            Playlists = $"{Languages}tam.m3u",
        },
    ];

    /// <summary>
    /// Gets the fixed free channel categories that have at least one playlist.
    /// </summary>
    /// <returns>The categories with unique ids.</returns>
    public static IReadOnlyList<FreeChannelCategory> GetCategories()
    {
        return DefaultCategories
            .Where(c => c.Id >= FreeChannelCategory.FirstId && GetPlaylistUrls(c.Playlists).Count > 0)
            .GroupBy(c => c.Id)
            .Select(g => g.First())
            .Select(c => new FreeChannelCategory
            {
                Id = c.Id,
                Name = string.IsNullOrWhiteSpace(c.Name) ? "FREE CHANNELS" : c.Name.Trim(),
                Playlists = c.Playlists,
                Groups = c.Groups ?? string.Empty,
                Keywords = c.Keywords ?? string.Empty,
            })
            .ToList();
    }

    /// <summary>
    /// Finds a configured free channel category.
    /// </summary>
    /// <param name="id">The category id.</param>
    /// <returns>The category, or null if the id is not a free channel category.</returns>
    public static FreeChannelCategory? FindCategory(int id) =>
        id >= FreeChannelCategory.FirstId ? GetCategories().FirstOrDefault(c => c.Id == id) : null;

    /// <summary>
    /// Gets the default channel number for the channel at the given position in a category.
    /// Each category gets its own block of numbers: 9001, 10001, 11001, ...
    /// </summary>
    /// <param name="category">The category.</param>
    /// <param name="index">The position in the category's sorted channel list.</param>
    /// <returns>The channel number.</returns>
    public static int DefaultNumber(FreeChannelCategory category, int index) =>
        FirstNumber + (Math.Clamp(category.Id - FreeChannelCategory.FirstId, 0, 1000) * NumbersPerCategory) + index;

    /// <summary>
    /// Adds the [FREE] tag to a channel name so users can tell free channels from provider channels.
    /// Applied to override names too; a name that already contains the tag is left as is.
    /// </summary>
    /// <param name="name">The playlist or override name.</param>
    /// <returns>The name ending in [FREE].</returns>
    public static string TagName(string name)
    {
        const string Tag = "[FREE]";
        string trimmed = name.Trim();
        return trimmed.Contains(Tag, StringComparison.OrdinalIgnoreCase) ? trimmed : trimmed + " " + Tag;
    }

    /// <summary>
    /// Gets the channels of a category that match its groups and keywords, sorted by name.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching channels.</returns>
    public async Task<IReadOnlyList<FreeChannel>> GetChannelsAsync(FreeChannelCategory category, CancellationToken cancellationToken)
    {
        List<Regex> keywords = ParseKeywords(category.Keywords);
        HashSet<string> groups = SplitList(category.Groups).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, FreeChannel> byUrl = new(StringComparer.Ordinal);
        foreach (string url in GetPlaylistUrls(category.Playlists))
        {
            foreach (FreeChannel channel in await GetPlaylistAsync(url, cancellationToken).ConfigureAwait(false))
            {
                if ((groups.Count == 0 || channel.Groups.Any(groups.Contains))
                    && (keywords.Count == 0 || keywords.Any(k => k.IsMatch(channel.Name))))
                {
                    byUrl.TryAdd(channel.Url, channel);
                }
            }
        }

        // Ids must be unique; two playlists can list the same channel name with different URLs.
        return byUrl.Values
            .GroupBy(c => c.Id)
            .Select(g => g.First())
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Gets the free channels ticked on the Live TV page, across all categories, with their default numbers.
    /// A channel ticked in two categories is returned once, for the first category.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The selected channels and their numbers.</returns>
    public async Task<IReadOnlyList<(FreeChannel Channel, int Number)>> GetSelectedChannelsAsync(CancellationToken cancellationToken)
    {
        SerializableDictionary<int, HashSet<int>> selection = Plugin.Instance.Configuration.LiveTv;
        List<(FreeChannel Channel, int Number)> result = [];
        HashSet<int> seen = [];
        foreach (FreeChannelCategory category in GetCategories())
        {
            if (!selection.TryGetValue(category.Id, out HashSet<int>? selected))
            {
                continue;
            }

            IReadOnlyList<FreeChannel> channels = await GetChannelsAsync(category, cancellationToken).ConfigureAwait(false);
            for (int i = 0; i < channels.Count; i++)
            {
                FreeChannel channel = channels[i];
                if ((selected.Count == 0 || selected.Contains(channel.Id)) && seen.Add(channel.Id))
                {
                    result.Add((channel, DefaultNumber(category, i)));
                }
            }
        }

        return result;
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();

    /// <summary>
    /// Finds a free channel by its id in any configured category.
    /// </summary>
    /// <param name="id">The channel id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The channel, or null if it no longer exists.</returns>
    public async Task<FreeChannel?> FindAsync(int id, CancellationToken cancellationToken)
    {
        foreach (FreeChannelCategory category in GetCategories())
        {
            IReadOnlyList<FreeChannel> channels = await GetChannelsAsync(category, cancellationToken).ConfigureAwait(false);
            FreeChannel? channel = channels.FirstOrDefault(c => c.Id == id);
            if (channel is not null)
            {
                return channel;
            }
        }

        return null;
    }

    /// <summary>
    /// Downloads and parses one playlist, cached for 30 minutes. A failed download keeps the last good copy.
    /// </summary>
    private async Task<IReadOnlyList<FreeChannel>> GetPlaylistAsync(string url, CancellationToken cancellationToken)
    {
        if (_playlists.TryGetValue(url, out var cached) && DateTime.UtcNow - cached.FetchedAt < _cacheDuration)
        {
            return cached.Channels;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_playlists.TryGetValue(url, out cached) && DateTime.UtcNow - cached.FetchedAt < _cacheDuration)
            {
                return cached.Channels;
            }

            try
            {
                string content = await httpClientFactory.CreateClient(NamedClient.Default)
                    .GetStringAsync(new Uri(url), cancellationToken)
                    .ConfigureAwait(false);
                List<FreeChannel> channels = Parse(content).ToList();
                _playlists[url] = (DateTime.UtcNow, channels);
                logger.LogInformation("Loaded {Count} channels from free playlist {Url}.", channels.Count, url);
                return channels;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested
                && ex is HttpRequestException or TaskCanceledException or UriFormatException or ArgumentException)
            {
                logger.LogWarning("Failed to load free channel playlist {Url}: {Message}", url, ex.Message);
                return _playlists.TryGetValue(url, out var stale) ? stale.Channels : [];
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Parses an M3U playlist.
    /// </summary>
    /// <param name="content">The playlist text.</param>
    /// <returns>The channels in the playlist.</returns>
    public static IEnumerable<FreeChannel> Parse(string content)
    {
        string? name = null;
        string? tvgId = null;
        string? logo = null;
        string[] groups = [];
        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);

        foreach (string raw in content.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase))
            {
                int comma = FindNameSeparator(line);
                name = comma >= 0 ? line[(comma + 1)..].Trim() : null;
                string attributes = comma >= 0 ? line[..comma] : line;
                tvgId = null;
                logo = null;
                groups = [];
                headers = new(StringComparer.OrdinalIgnoreCase);
                foreach (Match m in _attributeRegex.Matches(attributes))
                {
                    string value = m.Groups[2].Value;
                    switch (m.Groups[1].Value.ToLowerInvariant())
                    {
                        case "tvg-id":
                            tvgId = value;
                            break;
                        case "tvg-logo":
                            logo = value;
                            break;
                        case "group-title":
                            groups = value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                            break;
                        case "http-user-agent":
                        case "user-agent":
                            headers["User-Agent"] = SanitizeHeader(value);
                            break;
                        case "http-referrer":
                        case "referrer":
                            headers["Referer"] = SanitizeHeader(value);
                            break;
                    }
                }

                continue;
            }

            if (line.StartsWith("#EXTVLCOPT:", StringComparison.OrdinalIgnoreCase))
            {
                string option = line["#EXTVLCOPT:".Length..];
                int eq = option.IndexOf('=', StringComparison.Ordinal);
                if (eq > 0)
                {
                    string optionName = option[..eq].Trim().ToLowerInvariant();
                    string value = option[(eq + 1)..].Trim();
                    if (optionName == "http-user-agent")
                    {
                        headers["User-Agent"] = SanitizeHeader(value);
                    }
                    else if (optionName == "http-referrer")
                    {
                        headers["Referer"] = SanitizeHeader(value);
                    }
                }

                continue;
            }

            if (line.StartsWith('#'))
            {
                continue;
            }

            // Jellyfin puts the URL and headers inside quotes on the FFmpeg command line, so reject anything
            // that could break out of them. Playlists are third-party input.
            if (name is not null && line.IndexOfAny(['"', ' ', '\\']) < 0
                && Uri.TryCreate(line, UriKind.Absolute, out Uri? uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                yield return new FreeChannel(StableId(tvgId + "|" + name), name, line, string.IsNullOrWhiteSpace(logo) ? null : logo, headers, groups, string.IsNullOrWhiteSpace(tvgId) ? null : tvgId);
            }

            name = null;
        }
    }

    private static string SanitizeHeader(string value) =>
        new(value.Where(c => c != '"' && c != '\\' && !char.IsControl(c)).ToArray());

    private static List<string> GetPlaylistUrls(string? playlists) =>
        (playlists ?? string.Empty)
            .Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static string[] SplitList(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static List<Regex> ParseKeywords(string? keywords) =>
        SplitList(keywords)
            // Whole words: no letter or digit right before or after. Unlike \b this also works for
            // keywords that start or end with punctuation, e.g. "mtv (united states)" or "e! east".
            .Select(k => new Regex(@"(?<!\w)" + Regex.Escape(k) + @"(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToList();

    /// <summary>
    /// Finds the comma that separates the attributes from the display name, ignoring commas inside quotes.
    /// </summary>
    private static int FindNameSeparator(string line)
    {
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                quoted = !quoted;
            }
            else if (line[i] == ',' && !quoted)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Ids are kept in 1,000,000,000-1,999,999,998 so they can never equal an Xtream stream id,
    /// which matters because channel overrides are stored by id for both kinds of channel.
    /// </summary>
    private static int StableId(string key)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        uint value = BitConverter.ToUInt32(hash, 0);
        return FirstId + (int)(value % 999_999_999);
    }
}
