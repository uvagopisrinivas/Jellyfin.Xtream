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
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Xtream.Client.Models;
using Jellyfin.Xtream.Providers;
using Jellyfin.Xtream.Service;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream;

/// <summary>
/// The Xtream Codes API channel.
/// </summary>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
/// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
public class VodChannel(ILogger<VodChannel> logger, ILibraryManager libraryManager) : IChannel, IDisableMediaSourceDisplay, IRequiresMediaInfoCallback
{
    /// <summary>
    /// The most get_vod_info calls one category listing makes to fill in missing durations.
    /// </summary>
    private const int MaxRunTimeFetches = 50;

    /// <inheritdoc />
    public string? Name => "Xtream Video On-Demand";

    /// <inheritdoc />
    public string? Description => "Video On-Demand streamed from the Xtream-compatible server.";

    /// <inheritdoc />
    public string DataVersion => Plugin.Instance.DataVersion;

    /// <inheritdoc />
    public string HomePageUrl => string.Empty;

    /// <inheritdoc />
    public ChannelParentalRating ParentalRating => ChannelParentalRating.GeneralAudience;

    /// <inheritdoc />
    public InternalChannelFeatures GetChannelFeatures()
    {
        return new()
        {
            ContentTypes = [
                ChannelMediaContentType.Movie,
            ],
            MediaTypes = [
                ChannelMediaType.Video
            ],
        };
    }

    /// <inheritdoc />
    public Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken cancellationToken)
    {
        switch (type)
        {
            default:
                throw new ArgumentException("Unsupported image type: " + type);
        }
    }

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedChannelImages()
    {
        return new List<ImageType>
        {
            // ImageType.Primary
        };
    }

    /// <inheritdoc />
    public async Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrEmpty(query.FolderId))
            {
                return await GetCategories(cancellationToken).ConfigureAwait(false);
            }

            Guid guid = Guid.Parse(query.FolderId);
            StreamService.FromGuid(guid, out int prefix, out int categoryId, out int _, out int _);
            if (prefix == StreamService.VodCategoryPrefix)
            {
                return await GetStreams(categoryId, cancellationToken).ConfigureAwait(false);
            }

            return new ChannelItemResult()
            {
                TotalRecordCount = 0,
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get channel items");
            return new ChannelItemResult()
            {
                TotalRecordCount = 0,
            };
        }
    }

    private static ChannelItemInfo CreateChannelItemInfo(StreamInfo stream, long? runTimeTicks)
    {
        ParsedName parsedName = StreamService.ParseName(stream.Name);

        DateTime? dateCreated = null;
        if (!string.IsNullOrWhiteSpace(stream.Added) && long.TryParse(stream.Added, CultureInfo.InvariantCulture, out long added) && added > 0)
        {
            dateCreated = DateTimeOffset.FromUnixTimeSeconds(added).DateTime;
        }

        // Build media source from the stream list data only.
        // Detailed VOD info (duration, TMDB ID, audio/video codec details) is
        // fetched later by XtreamVodProvider during metadata refresh, so we
        // skip the per-item GetVodInfoAsync call here to keep browsing fast.
        List<MediaSourceInfo> sources =
        [
            Plugin.Instance.StreamService.GetMediaSourceInfo(
                StreamType.Vod,
                stream.StreamId,
                stream.ContainerExtension,
                durationSecs: runTimeTicks is long t ? (int)(t / TimeSpan.TicksPerSecond) : null,
                name: stream.Name)
        ];

        string? imageUrl = RewriteImageUrl(stream.StreamIcon);

        return new ChannelItemInfo()
        {
            ContentType = ChannelMediaContentType.Movie,
            DateCreated = dateCreated,
            DateModified = StreamService.MediaSourceSchemaDate,
            Id = $"{StreamService.StreamPrefix}{stream.StreamId}",
            ImageUrl = imageUrl,
            IsLiveStream = false,
            MediaSources = sources,
            MediaType = ChannelMediaType.Video,
            // Jellyfin copies this to the movie on every listing, so it must not be left empty.
            RunTimeTicks = runTimeTicks,
            Name = parsedName.Title,
            Tags = new List<string>(parsedName.Tags),
            Type = ChannelItemType.Media,
            ProviderIds = { { XtreamVodProvider.ProviderName, stream.StreamId.ToString(CultureInfo.InvariantCulture) } },
        };
    }

    private async Task<ChannelItemResult> GetCategories(CancellationToken cancellationToken)
    {
        IEnumerable<Category> categories = await Plugin.Instance.StreamService.GetVodCategories(cancellationToken).ConfigureAwait(false);
        List<ChannelItemInfo> items = [];

        foreach (var category in categories)
        {
            try
            {
                items.Add(StreamService.CreateChannelItemInfo(StreamService.VodCategoryPrefix, category));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Skipping VOD category {CategoryId} due to error", category.CategoryId);
            }
        }

        return new()
        {
            Items = items,
            TotalRecordCount = items.Count
        };
    }

    /// <summary>
    /// Rewrites image URLs from the Xtream API to use the configured BaseUrl.
    /// Provider images hosted on the Xtream server use the path /images/{hash}.ext
    /// but the host in the URL may be wrong. External CDN URLs are left unchanged.
    /// </summary>
    private static string? RewriteImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) &&
            uri.AbsolutePath.StartsWith("/images/", StringComparison.OrdinalIgnoreCase))
        {
            string baseUrl = Plugin.Instance.Configuration.BaseUrl.TrimEnd('/');
            return $"{baseUrl}{uri.AbsolutePath}";
        }

        return url;
    }

    private async Task<ChannelItemResult> GetStreams(int categoryId, CancellationToken cancellationToken)
    {
        List<StreamInfo> streams = (await Plugin.Instance.StreamService.GetVodStreams(categoryId, cancellationToken).ConfigureAwait(false)).ToList();
        Dictionary<int, long?> runtimes = await GetRunTimesAsync(streams, cancellationToken).ConfigureAwait(false);
        List<ChannelItemInfo> items = [];
        foreach (var stream in streams)
        {
            try
            {
                items.Add(CreateChannelItemInfo(stream, runtimes.GetValueOrDefault(stream.StreamId)));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Skipping VOD stream {StreamId} in category {CategoryId} due to error", stream.StreamId, categoryId);
            }
        }

        return new()
        {
            Items = items,
            TotalRecordCount = items.Count
        };
    }

    /// <summary>
    /// Durations for a category's movies. The movie list has none, and Jellyfin copies the listed duration to the
    /// movie on every listing, so without this a known duration would be wiped. Movies that already have a duration
    /// in Jellyfin keep it (no provider call); the rest are fetched with get_vod_info, newest first, a few at a time
    /// and at most <see cref="MaxRunTimeFetches"/> per listing (later listings fetch the rest).
    /// </summary>
    private async Task<Dictionary<int, long?>> GetRunTimesAsync(List<StreamInfo> streams, CancellationToken cancellationToken)
    {
        Dictionary<int, long?> result = [];
        List<StreamInfo> missing = [];
        foreach (StreamInfo stream in streams)
        {
            long? known = null;
            try
            {
                // Same id Jellyfin's channel manager uses for channel movies.
                string idToHash = $"{StreamService.StreamPrefix}{stream.StreamId}" + Name + "16";
                Guid itemId = libraryManager.GetNewItemId(idToHash, typeof(Movie));
                known = libraryManager.GetItemById(itemId)?.RunTimeTicks;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Could not look up VOD {StreamId}", stream.StreamId);
            }

            if (known is > 0)
            {
                result[stream.StreamId] = known;
            }
            else
            {
                missing.Add(stream);
            }
        }

        using SemaphoreSlim gate = new(4, 4);
        IEnumerable<Task> fetches = missing
            .OrderByDescending(s => long.TryParse(s.Added, CultureInfo.InvariantCulture, out long added) ? added : 0)
            .Take(MaxRunTimeFetches)
            .Select(async stream =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    VodStreamInfo info = await Plugin.Instance.StreamService.GetCachedVodInfoAsync(stream.StreamId, cancellationToken).ConfigureAwait(false);
                    if (info.Info?.DurationSecs is int secs && secs > 0)
                    {
                        lock (result)
                        {
                            result[stream.StreamId] = secs * TimeSpan.TicksPerSecond;
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    logger.LogDebug(ex, "Could not load duration for VOD {StreamId}", stream.StreamId);
                }
                finally
                {
                    gate.Release();
                }
            });
        await Task.WhenAll(fetches).ConfigureAwait(false);
        if (missing.Count > 0)
        {
            logger.LogInformation("VOD durations: {Fetched} of {Missing} missing fetched ({Total} movies)", Math.Min(missing.Count, MaxRunTimeFetches), missing.Count, streams.Count);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<MediaSourceInfo>> GetChannelItemMediaInfo(string id, CancellationToken cancellationToken)
    {
        // The id is formatted as "{StreamPrefix}{streamId}" from CreateChannelItemInfo.
        string prefix = StreamService.StreamPrefix.ToString(CultureInfo.InvariantCulture);
        string streamIdStr = id.StartsWith(prefix, StringComparison.Ordinal)
            ? id[prefix.Length..]
            : id;

        if (!int.TryParse(streamIdStr, CultureInfo.InvariantCulture, out int streamId))
        {
            logger.LogWarning("Unable to parse VOD stream id from channel item id: {Id}", id);
            return Enumerable.Empty<MediaSourceInfo>();
        }

        // Fetch detailed VOD info (duration, codecs) at play time
        int? durationSecs = null;
        int bitrateKbps = 0;
        VideoInfo? videoInfo = null;
        AudioInfo? audioInfo = null;
        string? extension = null;
        string? name = null;

        try
        {
            VodStreamInfo vodInfo = await Plugin.Instance.StreamService.GetCachedVodInfoAsync(streamId, cancellationToken).ConfigureAwait(false);
            if (vodInfo.Info != null)
            {
                durationSecs = vodInfo.Info.DurationSecs;
                bitrateKbps = vodInfo.Info.Bitrate;
                videoInfo = vodInfo.Info.Video;
                audioInfo = vodInfo.Info.Audio;
            }

            if (vodInfo.MovieData != null)
            {
                extension = vodInfo.MovieData.ContainerExtension;
                name = vodInfo.MovieData.Name;
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to fetch VOD info for stream {StreamId}, falling back to basic media source", streamId);
        }

        var mediaSource = Plugin.Instance.StreamService.GetMediaSourceInfo(
            StreamType.Vod,
            streamId,
            extension,
            durationSecs: durationSecs,
            videoInfo: videoInfo,
            audioInfo: audioInfo,
            name: name);

        StreamService.ApplyBitrate(mediaSource, bitrateKbps);
        return new[] { mediaSource };
    }

    /// <inheritdoc />
    public bool IsEnabledFor(string userId)
    {
        return Plugin.Instance.Configuration.IsVodVisible;
    }
}
