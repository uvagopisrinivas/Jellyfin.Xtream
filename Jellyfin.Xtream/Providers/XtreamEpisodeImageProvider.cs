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
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Xtream.Client;
using Jellyfin.Xtream.Client.Models;
using Jellyfin.Xtream.Service;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream.Providers;

/// <summary>
/// Gives Xtream series folders and episodes a Thumb and a Backdrop. Channel items can only bring one image
/// (Primary); Jellyfin asks image providers for the missing types when it refreshes an item.
/// Series folder: the series backdrop, else the series cover.
/// Episode with its own still: the still. Episode without a still: the series backdrop, else the series cover.
/// Only items created by this plugin's series channel are supported; library items are not touched.
/// </summary>
/// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
/// <param name="xtreamClient">Instance of the <see cref="IXtreamClient"/> interface.</param>
/// <param name="memoryCache">Instance of the <see cref="IMemoryCache"/> interface.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
public class XtreamEpisodeImageProvider(
    IHttpClientFactory httpClientFactory,
    IXtreamClient xtreamClient,
    IMemoryCache memoryCache,
    ILogger<XtreamEpisodeImageProvider> logger) : IRemoteImageProvider, IHasOrder
{
    /// <inheritdoc />
    public string Name => "Xtream series images";

    /// <inheritdoc />
    public int Order => 0;

    /// <inheritdoc />
    public bool Supports(BaseItem item)
    {
        int prefix = Prefix(item);
        return prefix == StreamService.SeriesPrefix || prefix == StreamService.EpisodePrefix;
    }

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedImages(BaseItem item) => [ImageType.Thumb, ImageType.Backdrop];

    /// <inheritdoc />
    public async Task<IEnumerable<RemoteImageInfo>> GetImages(BaseItem item, CancellationToken cancellationToken)
    {
        string? url = await GetLandscapeUrlAsync(item, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(url))
        {
            return [];
        }

        return
        [
            new RemoteImageInfo { ProviderName = Name, Type = ImageType.Thumb, Url = url },
            new RemoteImageInfo { ProviderName = Name, Type = ImageType.Backdrop, Url = url },
        ];
    }

    /// <inheritdoc />
    public async Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return await httpClientFactory.CreateClient(NamedClient.Default).GetAsync(uri, cancellationToken).ConfigureAwait(false);
        }

        // A Primary image already saved locally (used when the series info cannot be loaded).
        if (!File.Exists(url))
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        byte[] data = await File.ReadAllBytesAsync(url, cancellationToken).ConfigureAwait(false);
        ByteArrayContent content = new(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(Path.GetExtension(url).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "image/jpeg",
        });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    /// <summary>
    /// Picks the Thumb/Backdrop picture for a series folder or episode.
    /// </summary>
    /// <param name="series">The series info, or null when it could not be loaded.</param>
    /// <param name="episodeId">The episode id, or 0 for a series folder.</param>
    /// <param name="primaryPath">The item's current Primary image, used when the series info is missing.</param>
    /// <returns>The image URL or path, or null when there is none.</returns>
    internal static string? PickLandscape(SeriesStreamInfo? series, int episodeId, string? primaryPath)
    {
        if (series is null)
        {
            return string.IsNullOrEmpty(primaryPath) ? null : primaryPath;
        }

        if (episodeId > 0)
        {
            string? still = series.Episodes?.Values
                .Where(e => e is not null)
                .SelectMany(e => e)
                .FirstOrDefault(e => e?.EpisodeId == episodeId)?.Info?.MovieImage;
            if (!string.IsNullOrWhiteSpace(still))
            {
                return SeriesChannel.RewriteImageUrl(still);
            }
        }

        string? backdrop = series.Info?.BackdropPaths?
            .Select(SeriesChannel.RewriteImageUrl)
            .FirstOrDefault(u => !string.IsNullOrEmpty(u));
        return backdrop ?? SeriesChannel.RewriteImageUrl(series.Info?.Cover)
            ?? (string.IsNullOrEmpty(primaryPath) ? null : primaryPath);
    }

    private static int Prefix(BaseItem? item)
    {
        if (item is null || !Guid.TryParse(item.ExternalId, out Guid id))
        {
            return 0;
        }

        StreamService.FromGuid(id, out int prefix, out int _, out int _, out int _);
        return prefix;
    }

    private async Task<string?> GetLandscapeUrlAsync(BaseItem item, CancellationToken cancellationToken)
    {
        // Series folder id: ToGuid(SeriesPrefix, category, series, 0). The episode id has no series id, but its
        // season folder parent does: ToGuid(SeasonPrefix, category, series, season).
        int seriesId = 0;
        int episodeId = 0;
        if (Guid.TryParse(item.ExternalId, out Guid itemGuid))
        {
            StreamService.FromGuid(itemGuid, out int prefix, out int _, out int second, out int third);
            if (prefix == StreamService.SeriesPrefix)
            {
                seriesId = second;
            }
            else if (prefix == StreamService.EpisodePrefix)
            {
                episodeId = third;
                BaseItem? parent = item.GetParent();
                if (Prefix(parent) == StreamService.SeasonPrefix && Guid.TryParse(parent?.ExternalId, out Guid seasonGuid))
                {
                    StreamService.FromGuid(seasonGuid, out int _, out int _, out seriesId, out int _);
                }
            }
        }

        SeriesStreamInfo? series = seriesId > 0 ? await GetSeriesAsync(seriesId, cancellationToken).ConfigureAwait(false) : null;
        return PickLandscape(series, episodeId, item.GetImagePath(ImageType.Primary, 0));
    }

    private async Task<SeriesStreamInfo?> GetSeriesAsync(int seriesId, CancellationToken cancellationToken)
    {
        // One get_series_info call per series per hour, not one per episode.
        string key = $"xtream-series-images-{seriesId}";
        if (memoryCache.TryGetValue(key, out SeriesStreamInfo? cached))
        {
            return cached;
        }

        SeriesStreamInfo? series = null;
        try
        {
            series = await xtreamClient.GetSeriesStreamsBySeriesAsync(Plugin.Instance.Creds, seriesId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or Newtonsoft.Json.JsonException
                                   || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Could not load series {SeriesId} for images", seriesId);
        }

        memoryCache.Set(key, series, TimeSpan.FromHours(1));
        return series;
    }
}
