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
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Xtream.Client;
using Jellyfin.Xtream.Client.Models;
using Jellyfin.Xtream.Configuration;
using Jellyfin.Xtream.Service;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream;

/// <summary>
/// Class LiveTvService.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="LiveTvService"/> class.
/// </remarks>
/// <param name="appHost">Instance of the <see cref="IServerApplicationHost"/> interface.</param>
/// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
/// <param name="memoryCache">Instance of the <see cref="IMemoryCache"/> interface.</param>
/// <param name="xtreamClient">Instance of the <see cref="IXtreamClient"/> interface.</param>
/// <param name="freeChannels">Instance of the <see cref="FreeChannelService"/> class.</param>
/// <param name="freeGuide">Instance of the <see cref="FreeGuideService"/> class.</param>
public class LiveTvService(IServerApplicationHost appHost, IHttpClientFactory httpClientFactory, ILogger<LiveTvService> logger, IMemoryCache memoryCache, IXtreamClient xtreamClient, FreeChannelService freeChannels, FreeGuideService freeGuide) : ILiveTvService, ISupportsDirectStreamProvider
{
    private const string DefaultUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36";

    /// <inheritdoc />
    public string Name => "Xtream Live";

    /// <inheritdoc />
    public string HomePageUrl => string.Empty;

    /// <inheritdoc />
    public async Task<IEnumerable<ChannelInfo>> GetChannelsAsync(CancellationToken cancellationToken)
    {
        Plugin plugin = Plugin.Instance;
        HashSet<int> restrictedCategoryIds = await GetRestrictedCategoryIds(cancellationToken).ConfigureAwait(false);
        string restrictedTag = plugin.Configuration.RestrictedTag?.Trim() ?? string.Empty;
        List<ChannelInfo> items = [];
        foreach (StreamInfo channel in await plugin.StreamService.GetLiveStreamsWithOverrides(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                ParsedName parsed = StreamService.ParseName(channel.Name);
                string? imageUrl = !string.IsNullOrWhiteSpace(channel.StreamIcon) ? channel.StreamIcon : null;
                string[] tags = [.. parsed.Tags, ChannelAccessService.RegularTag];
                if (restrictedTag.Length > 0
                    && channel.CategoryId.HasValue
                    && restrictedCategoryIds.Contains(channel.CategoryId.Value))
                {
                    tags = [.. tags, restrictedTag];
                }

                items.Add(new ChannelInfo()
                {
                    Id = StreamService.ToGuid(StreamService.LiveTvPrefix, channel.StreamId, 0, 0).ToString(),
                    Number = channel.Num.ToString(CultureInfo.InvariantCulture),
                    ImageUrl = imageUrl,
                    Name = parsed.Title,
                    Tags = tags,
                });
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Skipping live channel {StreamId} due to error", channel.StreamId);
            }
        }

        items.AddRange(await GetFreeChannelInfosAsync(cancellationToken).ConfigureAwait(false));
        return items;
    }

    /// <summary>
    /// Gets the free M3U channels selected on the Live TV configuration page.
    /// A failure here never affects the provider's channels.
    /// </summary>
    private async Task<List<ChannelInfo>> GetFreeChannelInfosAsync(CancellationToken cancellationToken)
    {
        List<ChannelInfo> items = [];
        try
        {
            var overrides = Plugin.Instance.Configuration.LiveTvOverrides;
            foreach ((FreeChannel channel, int number) in await freeChannels.GetSelectedChannelsAsync(cancellationToken).ConfigureAwait(false))
            {
                overrides.TryGetValue(channel.Id, out ChannelOverrides? custom);
                string? logo = !string.IsNullOrWhiteSpace(custom?.LogoUrl) ? custom.LogoUrl : channel.LogoUrl;
                items.Add(new ChannelInfo()
                {
                    Id = StreamService.ToGuid(StreamService.FreeChannelPrefix, channel.Id, 0, 0).ToString(),
                    Number = (custom?.Number ?? number).ToString(CultureInfo.InvariantCulture),
                    ImageUrl = logo,
                    Name = FreeChannelService.TagName(!string.IsNullOrWhiteSpace(custom?.Name) ? custom.Name : channel.Name),
                    Tags = ["free-channel", ChannelAccessService.FreeTag],
                });
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to load free channels");
        }

        return items;
    }

    /// <summary>
    /// Loads a free channel's playlist and, when it lists several renditions, returns the best one up to
    /// 1080p. Returns null (use the original URL) on any failure or when there is nothing to pick.
    /// </summary>
    private async Task<Uri?> PickFreeVariantAsync(FreeChannel channel, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(channel.Url, UriKind.Absolute, out Uri? url)
            || !url.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            foreach (KeyValuePair<string, string> header in headers)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            using HttpResponseMessage response = await httpClientFactory.CreateClient(NamedClient.Default)
                .SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            string playlist = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            Uri? variant = HlsVariantSelector.PickVariant(playlist, response.RequestMessage?.RequestUri ?? url);
            if (variant is not null)
            {
                logger.LogInformation("Free channel {Name}: using one rendition instead of the full playlist for a faster start", channel.Name);
            }

            return variant;
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(ex, "Could not load playlist for free channel {Name}; using its URL as is", channel.Name);
            return null;
        }
    }

    private static MediaSourceInfo CreateFreeMediaSource(FreeChannel channel)
    {
        Dictionary<string, string> headers = new(channel.Headers, StringComparer.OrdinalIgnoreCase);
        headers.TryAdd("User-Agent", DefaultUserAgent);

        return new MediaSourceInfo()
        {
            // Jellyfin caches the probe of a live stream forever, keyed by this id. The last number is a
            // probe cache version: v0.9.43 switched to a single rendition (often a different resolution and
            // profile than before), and the stale cached probe made browsers fail with bufferAddCodecError.
            Id = StreamService.ToGuid(StreamService.FreeChannelPrefix, channel.Id, 1, 1).ToString(),
            Name = channel.Name,
            Path = channel.Url,
            Protocol = MediaProtocol.Http,
            IsRemote = true,
            IsInfiniteStream = true,
            RequiresOpening = true,
            RequiresClosing = true,

            // A playlist URL cannot be handed to the client directly; FFmpeg remuxes or transcodes it.
            SupportsDirectPlay = Plugin.Instance.Configuration.FreeChannelsDirectPlay,
            SupportsDirectStream = true,
            SupportsTranscoding = true,
            SupportsProbing = true,
            RequiredHttpHeaders = headers,
        };
    }

    /// <summary>
    /// Resolves the configured restricted Live TV category names to provider category ids.
    /// </summary>
    private async Task<HashSet<int>> GetRestrictedCategoryIds(CancellationToken cancellationToken)
    {
        HashSet<string> names = (Plugin.Instance.Configuration.RestrictedLiveTvCategories ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0)
        {
            return [];
        }

        try
        {
            List<Category> categories = await xtreamClient.GetLiveCategoryAsync(Plugin.Instance.Creds, cancellationToken).ConfigureAwait(false);
            return categories
                .Where(c => names.Contains(c.CategoryName.Trim()))
                .Select(c => c.CategoryId)
                .ToHashSet();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to resolve restricted Live TV categories");
            return [];
        }
    }

    /// <inheritdoc />
    public Task CancelTimerAsync(string timerId, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task CreateTimerAsync(TimerInfo info, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task<IEnumerable<TimerInfo>> GetTimersAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IEnumerable<TimerInfo>>(new List<TimerInfo>());
    }

    /// <inheritdoc />
    public Task<IEnumerable<SeriesTimerInfo>> GetSeriesTimersAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IEnumerable<SeriesTimerInfo>>(new List<SeriesTimerInfo>());
    }

    /// <inheritdoc />
    public Task CreateSeriesTimerAsync(SeriesTimerInfo info, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task UpdateSeriesTimerAsync(SeriesTimerInfo info, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task UpdateTimerAsync(TimerInfo updatedTimer, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task CancelSeriesTimerAsync(string timerId, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public async Task<List<MediaSourceInfo>> GetChannelStreamMediaSources(string channelId, CancellationToken cancellationToken)
    {
        MediaSourceInfo source = await GetChannelStream(channelId, string.Empty, cancellationToken).ConfigureAwait(false);
        return [source];
    }

    /// <inheritdoc />
    public Task<MediaSourceInfo> GetChannelStream(string channelId, string streamId, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task CloseLiveStream(string id, CancellationToken cancellationToken)
    {
        logger.LogInformation("Closing livestream {ChannelId}", id);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<SeriesTimerInfo> GetNewTimerDefaultsAsync(CancellationToken cancellationToken, ProgramInfo? program = null)
    {
        return Task.FromResult(new SeriesTimerInfo
        {
            PostPaddingSeconds = 120,
            PrePaddingSeconds = 120,
            RecordAnyChannel = false,
            RecordAnyTime = true,
            RecordNewOnly = false
        });
    }

    /// <inheritdoc />
    public async Task<IEnumerable<ProgramInfo>> GetProgramsAsync(string channelId, DateTime startDateUtc, DateTime endDateUtc, CancellationToken cancellationToken)
    {
        Guid guid = Guid.Parse(channelId);
        StreamService.FromGuid(guid, out int prefix, out int streamId, out int _, out int _);
        if (prefix == StreamService.FreeChannelPrefix)
        {
            FreeChannel? free = await freeChannels.FindAsync(streamId, cancellationToken).ConfigureAwait(false);
            if (free is null)
            {
                return [];
            }

            IReadOnlyList<XmltvProgramme> programmes = await freeGuide.GetProgrammesAsync(free, startDateUtc, endDateUtc, cancellationToken).ConfigureAwait(false);
            return programmes.Select(p => new ProgramInfo()
            {
                Id = $"xtream-free-{streamId}-{p.Start.Ticks}",
                ChannelId = channelId,
                StartDate = p.Start,
                EndDate = p.End,
                Name = p.Title,
                Overview = p.Description,
                Genres = p.Categories.ToList(),
                IsNews = p.Categories.Any(c => c.Contains("news", StringComparison.OrdinalIgnoreCase)),
                IsMovie = p.Categories.Any(c => c.Contains("movie", StringComparison.OrdinalIgnoreCase) || c.Contains("film", StringComparison.OrdinalIgnoreCase)),
                IsSports = p.Categories.Any(c => c.Contains("sport", StringComparison.OrdinalIgnoreCase)),
                IsKids = p.Categories.Any(c => c.Contains("kids", StringComparison.OrdinalIgnoreCase) || c.Contains("children", StringComparison.OrdinalIgnoreCase)),
            }).ToList();
        }

        if (prefix != StreamService.LiveTvPrefix)
        {
            throw new ArgumentException("Unsupported channel");
        }

        string key = $"xtream-epg-{channelId}";
        ICollection<ProgramInfo>? items = null;
        if (memoryCache.TryGetValue(key, out ICollection<ProgramInfo>? o))
        {
            items = o;
        }
        else
        {
            items = new List<ProgramInfo>();
            Plugin plugin = Plugin.Instance;
            {
                EpgListings epgs = await xtreamClient.GetEpgInfoAsync(plugin.Creds, streamId, cancellationToken).ConfigureAwait(false);
                foreach (EpgInfo epg in epgs.Listings)
                {
                    try
                    {
                        items.Add(new()
                        {
                            Id = StreamService.ToGuid(StreamService.EpgPrefix, streamId, epg.Id, 0).ToString(),
                            ChannelId = channelId,
                            StartDate = epg.Start,
                            EndDate = epg.End,
                            Name = epg.Title,
                            Overview = epg.Description,
                        });
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Skipping EPG entry {EpgId} for channel {ChannelId} due to error", epg.Id, channelId);
                    }
                }
            }

            memoryCache.Set(key, items, DateTimeOffset.Now.AddMinutes(10));
        }

        return from epg in items
               where epg.EndDate >= startDateUtc && epg.StartDate < endDateUtc
               select epg;
    }

    /// <inheritdoc />
    public Task ResetTuner(string id, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public async Task<ILiveStream> GetChannelStreamWithDirectStreamProvider(string channelId, string streamId, List<ILiveStream> currentLiveStreams, CancellationToken cancellationToken)
    {
        Guid guid = Guid.Parse(channelId);
        StreamService.FromGuid(guid, out int prefix, out int channel, out int _, out int _);
        if (prefix == StreamService.FreeChannelPrefix)
        {
            FreeChannel free = await freeChannels.FindAsync(channel, cancellationToken).ConfigureAwait(false)
                ?? throw new ArgumentException("Free channel is no longer in the configured playlists.");
            MediaSourceInfo freeSource = CreateFreeMediaSource(free);
            ILiveStream? existing = currentLiveStreams.Find(s => s.TunerHostId == DirectUrlLiveSource.TunerHost && s.MediaSource.Id == freeSource.Id);
            if (existing is null)
            {
                Uri? variant = await PickFreeVariantAsync(free, freeSource.RequiredHttpHeaders, cancellationToken).ConfigureAwait(false);
                if (variant is not null)
                {
                    freeSource.Path = variant.ToString();
                }

                existing = new DirectUrlLiveSource(freeSource);
            }

            existing.ConsumerCount++;
            logger.LogInformation("Opening free channel {Name} from {Url}", free.Name, existing.MediaSource.Path);
            return existing;
        }

        if (prefix != StreamService.LiveTvPrefix)
        {
            throw new ArgumentException("Unsupported channel");
        }

        Plugin plugin = Plugin.Instance;
        MediaSourceInfo mediaSourceInfo = plugin.StreamService.GetMediaSourceInfo(StreamType.Live, channel, restream: true);
        ILiveStream? stream = currentLiveStreams.Find(stream => stream.TunerHostId == Restream.TunerHost && stream.MediaSource.Id == mediaSourceInfo.Id);

        if (stream == null)
        {
            stream = new Restream(appHost, httpClientFactory, logger, mediaSourceInfo);
            await stream.Open(cancellationToken).ConfigureAwait(false);
        }

        stream.ConsumerCount++;
        return stream;
    }
}
