// Copyright (C) 2022  Kevin Jilissen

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
/// Loads free channels from M3U playlists (e.g. iptv-org) and filters them by keyword.
/// These channels are streamed directly from their own URL and never use the Xtream provider.
/// </summary>
/// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
public sealed class FreeChannelService(IHttpClientFactory httpClientFactory, ILogger<FreeChannelService> logger) : IDisposable
{
    private const int FirstId = 1_000_000_000;
    private const int FirstNumber = 9001;
    private static readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(30);
    private static readonly Regex _attributeRegex = new("([a-zA-Z0-9-]+)=\"([^\"]*)\"", RegexOptions.Compiled);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private (string Key, DateTime FetchedAt, IReadOnlyList<FreeChannel> Channels)? _cache;

    /// <summary>
    /// Gets a value indicating whether free channels are configured.
    /// </summary>
    public static bool IsEnabled => GetPlaylistUrls(Plugin.Instance.Configuration).Count > 0;

    /// <summary>
    /// Gets the configured category name.
    /// </summary>
    public static string CategoryName
    {
        get
        {
            string name = Plugin.Instance.Configuration.FreeChannelCategoryName?.Trim() ?? string.Empty;
            return name.Length > 0 ? name : "FREE CHANNELS";
        }
    }

    /// <summary>
    /// Gets all free channels that match the configured keywords, sorted by name.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching channels.</returns>
    public async Task<IReadOnlyList<FreeChannel>> GetChannelsAsync(CancellationToken cancellationToken)
    {
        PluginConfiguration config = Plugin.Instance.Configuration;
        List<string> urls = GetPlaylistUrls(config);
        if (urls.Count == 0)
        {
            return [];
        }

        string key = string.Join('\n', urls) + "\n#" + (config.FreeChannelKeywords ?? string.Empty);
        if (_cache is { } cached && cached.Key == key && DateTime.UtcNow - cached.FetchedAt < _cacheDuration)
        {
            return cached.Channels;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cache is { } again && again.Key == key && DateTime.UtcNow - again.FetchedAt < _cacheDuration)
            {
                return again.Channels;
            }

            List<Regex> keywords = ParseKeywords(config.FreeChannelKeywords);
            Dictionary<string, FreeChannel> byUrl = new(StringComparer.Ordinal);
            int failed = 0;
            foreach (string url in urls)
            {
                string content;
                try
                {
                    content = await httpClientFactory.CreateClient(NamedClient.Default)
                        .GetStringAsync(new Uri(url), cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException)
                {
                    failed++;
                    logger.LogWarning("Failed to load free channel playlist {Url}: {Message}", url, ex.Message);
                    continue;
                }

                foreach (FreeChannel channel in Parse(content))
                {
                    if (keywords.Count == 0 || keywords.Any(k => k.IsMatch(channel.Name)))
                    {
                        byUrl.TryAdd(channel.Url, channel);
                    }
                }
            }

            // Ids must be unique; two playlists can list the same channel name with different URLs.
            List<FreeChannel> channels = byUrl.Values
                .GroupBy(c => c.Id)
                .Select(g => g.First())
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            logger.LogInformation("Loaded {Count} free channels from {Playlists} playlist(s).", channels.Count, urls.Count - failed);

            // Keep the previous list if every playlist failed, so a temporary outage does not remove channels.
            if (failed == urls.Count && _cache is { } previous)
            {
                return previous.Channels;
            }

            _cache = (key, DateTime.UtcNow, channels);
            return channels;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();

    /// <summary>
    /// Gets the free channels ticked on the Live TV page, with their default channel numbers.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The selected channels and their numbers; empty when the category is not selected.</returns>
    public async Task<IReadOnlyList<(FreeChannel Channel, int Number)>> GetSelectedChannelsAsync(CancellationToken cancellationToken)
    {
        if (!IsEnabled
            || !Plugin.Instance.Configuration.LiveTv.TryGetValue(StreamService.FreeChannelCategoryId, out HashSet<int>? selected))
        {
            return [];
        }

        IReadOnlyList<FreeChannel> channels = await GetChannelsAsync(cancellationToken).ConfigureAwait(false);
        return channels
            .Select((channel, index) => (Channel: channel, Number: DefaultNumber(index)))
            .Where(c => selected.Count == 0 || selected.Contains(c.Channel.Id))
            .ToList();
    }

    /// <summary>
    /// Gets the default channel number for the channel at the given position in the sorted list.
    /// </summary>
    /// <param name="index">The position in the list.</param>
    /// <returns>The channel number.</returns>
    public static int DefaultNumber(int index) => FirstNumber + index;

    /// <summary>
    /// Finds a free channel by its id.
    /// </summary>
    /// <param name="id">The channel id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The channel, or null if it no longer exists.</returns>
    public async Task<FreeChannel?> FindAsync(int id, CancellationToken cancellationToken)
    {
        IReadOnlyList<FreeChannel> channels = await GetChannelsAsync(cancellationToken).ConfigureAwait(false);
        return channels.FirstOrDefault(c => c.Id == id);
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
                yield return new FreeChannel(StableId(tvgId + "|" + name), name, line, string.IsNullOrWhiteSpace(logo) ? null : logo, headers);
            }

            name = null;
        }
    }

    private static string SanitizeHeader(string value) =>
        new(value.Where(c => c != '"' && c != '\\' && !char.IsControl(c)).ToArray());

    private static List<string> GetPlaylistUrls(PluginConfiguration config) =>
        (config.FreeChannelPlaylists ?? string.Empty)
            .Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static List<Regex> ParseKeywords(string? keywords) =>
        (keywords ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => new Regex(@"\b" + Regex.Escape(k) + @"\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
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
