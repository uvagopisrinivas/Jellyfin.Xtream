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
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Xtream.Client.Models;
using Jellyfin.Xtream.Service;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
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
public class SeriesChannel(ILogger<SeriesChannel> logger) : IChannel, IDisableMediaSourceDisplay
{
    /// <inheritdoc />
    public string? Name => "Xtream Series";

    /// <inheritdoc />
    public string? Description => "Series streamed from the Xtream-compatible server.";

    /// <inheritdoc />
    public string DataVersion => Plugin.Instance.DataVersion;

    /// <inheritdoc />
    public string HomePageUrl => string.Empty;

    /// <inheritdoc />
    public ChannelParentalRating ParentalRating => ChannelParentalRating.GeneralAudience;

    /// <inheritdoc />
    public InternalChannelFeatures GetChannelFeatures()
    {
        return new InternalChannelFeatures
        {
            ContentTypes = [
                ChannelMediaContentType.Episode,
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
            StreamService.FromGuid(guid, out int prefix, out int categoryId, out int seriesId, out int seasonId);
            if (prefix == StreamService.SeriesCategoryPrefix)
            {
                return await GetSeries(categoryId, cancellationToken).ConfigureAwait(false);
            }

            if (prefix == StreamService.SeriesPrefix)
            {
                logger.LogInformation("Getting seasons for seriesId={SeriesId}", seriesId);
                return await GetSeasons(seriesId, cancellationToken).ConfigureAwait(false);
            }

            if (prefix == StreamService.SeasonPrefix)
            {
                logger.LogInformation("Getting episodes for seriesId={SeriesId}, seasonId={SeasonId}", seriesId, seasonId);
                var result = await GetEpisodes(seriesId, seasonId, cancellationToken).ConfigureAwait(false);
                logger.LogInformation("Got {Count} episodes for seriesId={SeriesId}, seasonId={SeasonId}", result.Items.Count, seriesId, seasonId);
                return result;
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get channel items");
            return new ChannelItemResult()
            {
                TotalRecordCount = 0,
            };
        }

        return new ChannelItemResult()
        {
            TotalRecordCount = 0,
        };
    }

    private ChannelItemInfo? CreateChannelItemInfo(Series series)
    {
        try
        {
            string name = !string.IsNullOrWhiteSpace(series.Name) ? StreamService.ParseName(series.Name).Title : $"Series {series.SeriesId}";
            string? imageUrl = RewriteImageUrl(series.Cover);
            return new ChannelItemInfo()
            {
                FolderType = ChannelFolderType.Container,
                Id = StreamService.ToGuid(StreamService.SeriesPrefix, series.CategoryId, series.SeriesId, 0).ToString(),
                ImageUrl = imageUrl,
                Name = name,
                Type = ChannelItemType.Folder,
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create channel item for series {SeriesId} ({Name})", series.SeriesId, series.Name);
            return null;
        }
    }

    /// <summary>
    /// Rewrites image URLs from the Xtream API to use the configured BaseUrl.
    /// Provider images hosted on the Xtream server use the path /images/{hash}.ext
    /// but the host in the URL may be wrong. External CDN URLs (tmdb, hotstar, etc.)
    /// are left unchanged.
    /// </summary>
    /// <param name="url">The image URL from the provider.</param>
    /// <returns>The URL to use, or null when empty.</returns>
    internal static string? RewriteImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        // If the URL contains /images/ path, rewrite with configured BaseUrl
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.AbsolutePath.StartsWith("/images/", StringComparison.OrdinalIgnoreCase))
        {
            string baseUrl = Plugin.Instance.Configuration.BaseUrl.TrimEnd('/');
            return $"{baseUrl}{uri.AbsolutePath}";
        }

        // External CDN URLs (tmdb, hotstar, wikipedia, etc.) - use as-is
        return url;
    }

    private static List<string> GetGenres(string genreString)
    {
        return new(genreString.Split(',').Select(genre => genre.Trim()));
    }

    private static List<PersonInfo> GetPeople(string cast)
    {
        return cast.Split(',').Select(name => new PersonInfo()
        {
            Name = name.Trim()
        }).ToList();
    }

    private ChannelItemInfo CreateChannelItemInfo(int seriesId, SeriesStreamInfo series, int seasonId)
    {
        Client.Models.SeriesInfo serie = series.Info;
        string name = $"Season {seasonId}";
        string cover = series.Info.Cover;
        string? overview = null;
        DateTime? created = null;
        List<string> tags = [];

        Season? season = series.Seasons.FirstOrDefault(s => s.SeasonNumber == seasonId);
        if (season != null)
        {
            ParsedName parsedName = StreamService.ParseName(season.Name);
            name = parsedName.Title;
            tags.AddRange(parsedName.Tags);
            created = season.AirDate;
            overview = season.Overview;
            if (!string.IsNullOrEmpty(season.Cover))
            {
                cover = season.Cover;
            }
        }

        string? imageUrl = RewriteImageUrl(cover);
        logger.LogInformation("Season image for seriesId={SeriesId}, seasonId={SeasonId}: cover={Cover}, imageUrl={ImageUrl}", seriesId, seasonId, cover, imageUrl);

        return new()
        {
            DateCreated = created,
            FolderType = ChannelFolderType.Container,
            Id = StreamService.ToGuid(StreamService.SeasonPrefix, serie.CategoryId, seriesId, seasonId).ToString(),
            ImageUrl = imageUrl,
            IndexNumber = seasonId,
            Name = name,
            Overview = overview,
            Tags = tags,
            Type = ChannelItemType.Folder,
        };
    }

    private ChannelItemInfo? CreateChannelItemInfo(SeriesStreamInfo series, Season? season, Episode episode)
    {
        try
        {
            if (episode.EpisodeId <= 0)
            {
                logger.LogWarning("Skipping episode with invalid id {EpisodeId} in season {Season}", episode.EpisodeId, episode.Season);
                return null;
            }

            string title = !string.IsNullOrWhiteSpace(episode.Title) ? episode.Title : "Episode";
            string name = $"S{episode.Season:D2}E{episode.EpisodeNum:D2} - {title}";
            string? extension = !string.IsNullOrEmpty(episode.ContainerExtension) ? episode.ContainerExtension : null;

            List<MediaSourceInfo> sources =
            [
                Plugin.Instance.StreamService.GetMediaSourceInfo(
                    StreamType.Series,
                    episode.EpisodeId,
                    extension,
                    durationSecs: episode.Info?.DurationSecs,
                    videoInfo: episode.Info?.Video,
                    audioInfo: episode.Info?.Audio,
                    name: name)
            ];

            long? runTimeTicks = null;
            if (episode.Info?.DurationSecs != null && episode.Info.DurationSecs > 0)
            {
                runTimeTicks = episode.Info.DurationSecs * TimeSpan.TicksPerSecond;
            }

            return new()
            {
                ContentType = ChannelMediaContentType.Episode,
                DateCreated = episode.Added,
                DateModified = StreamService.MediaSourceSchemaDate,
                Id = StreamService.ToGuid(StreamService.EpisodePrefix, 0, 0, episode.EpisodeId).ToString(),
                // Fall back to the series cover also when the provider sends an empty movie_image.
                ImageUrl = RewriteImageUrl(string.IsNullOrWhiteSpace(episode.Info?.MovieImage) ? series.Info.Cover : episode.Info.MovieImage),
                IndexNumber = episode.EpisodeNum > 0 ? episode.EpisodeNum : null,
                IsLiveStream = false,
                MediaSources = sources,
                MediaType = ChannelMediaType.Video,
                Name = name,
                Overview = episode.Info?.Plot,
                ParentIndexNumber = episode.Season > 0 ? episode.Season : null,
                RunTimeTicks = runTimeTicks,
                Type = ChannelItemType.Media,
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create channel item for episode {EpisodeId} ({Title})", episode.EpisodeId, episode.Title);
            return null;
        }
    }

    private async Task<ChannelItemResult> GetCategories(CancellationToken cancellationToken)
    {
        IEnumerable<Category> categories = await Plugin.Instance.StreamService.GetSeriesCategories(cancellationToken).ConfigureAwait(false);
        List<ChannelItemInfo> items = new(
            categories.Select((Category category) => StreamService.CreateChannelItemInfo(StreamService.SeriesCategoryPrefix, category)));
        return new()
        {
            Items = items,
            TotalRecordCount = items.Count
        };
    }

    private async Task<ChannelItemResult> GetSeries(int categoryId, CancellationToken cancellationToken)
    {
        IEnumerable<Series> series = await Plugin.Instance.StreamService.GetSeries(categoryId, cancellationToken).ConfigureAwait(false);
        List<ChannelItemInfo> items = series
            .Select(CreateChannelItemInfo)
            .Where(item => item != null)
            .Cast<ChannelItemInfo>()
            .ToList();
        return new()
        {
            Items = items,
            TotalRecordCount = items.Count
        };
    }

    private async Task<ChannelItemResult> GetSeasons(int seriesId, CancellationToken cancellationToken)
    {
        IEnumerable<Tuple<SeriesStreamInfo, int>> seasons = await Plugin.Instance.StreamService.GetSeasons(seriesId, cancellationToken).ConfigureAwait(false);
        List<ChannelItemInfo> items = new(
            seasons.Select((Tuple<SeriesStreamInfo, int> tuple) => CreateChannelItemInfo(seriesId, tuple.Item1, tuple.Item2)));
        return new()
        {
            Items = items,
            TotalRecordCount = items.Count
        };
    }

    private async Task<ChannelItemResult> GetEpisodes(int seriesId, int seasonId, CancellationToken cancellationToken)
    {
        IEnumerable<Tuple<SeriesStreamInfo, Season?, Episode>> episodes = await Plugin.Instance.StreamService.GetEpisodes(seriesId, seasonId, cancellationToken).ConfigureAwait(false);
        List<ChannelItemInfo> items = episodes
            .Select((Tuple<SeriesStreamInfo, Season?, Episode> tuple) => CreateChannelItemInfo(tuple.Item1, tuple.Item2, tuple.Item3))
            .Where(item => item != null)
            .Cast<ChannelItemInfo>()
            .ToList();
        return new()
        {
            Items = items,
            TotalRecordCount = items.Count
        };
    }

    /// <inheritdoc />
    public bool IsEnabledFor(string userId)
    {
        return Plugin.Instance.Configuration.IsSeriesVisible;
    }
}
