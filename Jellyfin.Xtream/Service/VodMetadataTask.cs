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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Xtream.Providers;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// Queues a metadata refresh for Xtream movies that are still missing a rating or a duration, a few per second,
/// so the provider is not flooded. Jellyfin then fills them from get_vod_info in the background.
/// </summary>
/// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
/// <param name="providerManager">Instance of the <see cref="IProviderManager"/> interface.</param>
/// <param name="fileSystem">Instance of the <see cref="IFileSystem"/> interface.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
public class VodMetadataTask(
    ILibraryManager libraryManager,
    IProviderManager providerManager,
    IFileSystem fileSystem,
    ILogger<VodMetadataTask> logger) : IScheduledTask
{
    private static readonly TimeSpan _delayBetweenItems = TimeSpan.FromMilliseconds(500);

    /// <inheritdoc />
    public string Name => "Xtream: fill missing VOD metadata";

    /// <inheritdoc />
    public string Key => "XtreamFillVodMetadata";

    /// <inheritdoc />
    public string Description => "Refreshes Xtream movies that are missing a rating or a duration, two per second.";

    /// <inheritdoc />
    public string Category => "Library";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        IReadOnlyList<BaseItem> movies = libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie],
            Recursive = true,
        });
        List<BaseItem> missing = movies
            .Where(m => !m.ChannelId.Equals(Guid.Empty)
                        && m.ProviderIds is not null && m.ProviderIds.ContainsKey(XtreamVodProvider.ProviderName)
                        && (m.CommunityRating is null || m.RunTimeTicks is null or <= 0))
            .OrderByDescending(m => m.DateCreated)
            .ToList();
        logger.LogInformation("Xtream VOD metadata: {Missing} movies missing a rating or duration", missing.Count);

        MetadataRefreshOptions options = new(new DirectoryService(fileSystem))
        {
            MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
            ImageRefreshMode = MetadataRefreshMode.Default,
            ReplaceAllMetadata = false,
            ReplaceAllImages = false,
        };
        for (int i = 0; i < missing.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            providerManager.QueueRefresh(missing[i].Id, options, RefreshPriority.Low);
            progress.Report(100.0 * (i + 1) / missing.Count);
            await Task.Delay(_delayBetweenItems, cancellationToken).ConfigureAwait(false);
        }

        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() =>
    [
        new TaskTriggerInfo { Type = TaskTriggerInfoType.DailyTrigger, TimeOfDayTicks = TimeSpan.FromHours(3).Ticks },
    ];
}
