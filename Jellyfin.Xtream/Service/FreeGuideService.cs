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
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// Guide (EPG) data for free channels, from public XMLTV guides. Loaded on the first guide request of a
/// Refresh Guide run and kept for an hour (the parsed guides use about 100 MB), so a refresh downloads each guide once, not once per channel.
/// </summary>
/// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
/// <param name="memoryCache">Instance of the <see cref="IMemoryCache"/> interface; expired guides are removed from it, freeing the memory.</param>
public sealed class FreeGuideService(IHttpClientFactory httpClientFactory, ILogger<FreeGuideService> logger, IMemoryCache memoryCache) : IDisposable
{
    /// <summary>
    /// The guides, in lookup order. English channels match the first by tvg-id; Indian channels use the
    /// second, which has different ids, so it is also matched by channel name.
    /// </summary>
    private static readonly (string Url, bool MatchByName)[] _sources =
    [
        ("https://epg.kanya.io/us/guide.xml.gz", false),
        ("https://epgshare01.online/epgshare01/epg_ripper_IN1.xml.gz", true),
    ];

    private static readonly TimeSpan _cacheDuration = TimeSpan.FromHours(1);
    private static readonly TimeSpan _retryAfterFailure = TimeSpan.FromMinutes(30);

    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>
    /// Gets the programmes of a free channel between two times.
    /// </summary>
    /// <param name="channel">The free channel.</param>
    /// <param name="startUtc">The start of the range (UTC).</param>
    /// <param name="endUtc">The end of the range (UTC).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The programmes, empty when the channel is not in any guide.</returns>
    public async Task<IReadOnlyList<XmltvProgramme>> GetProgrammesAsync(FreeChannel channel, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken)
    {
        foreach ((string url, bool matchByName) in _sources)
        {
            XmltvGuide? guide = await GetGuideAsync(url, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<XmltvProgramme>? programmes = guide?.Find(channel.TvgId, channel.Name, matchByName);
            if (programmes is not null)
            {
                return programmes.Where(p => p.End > startUtc && p.Start < endUtc).ToList();
            }
        }

        return [];
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();

    private async Task<XmltvGuide?> GetGuideAsync(string url, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string key = "xtream-free-guide-" + url;
            if (memoryCache.TryGetValue(key, out XmltvGuide? cached))
            {
                // A failed load is cached as null, so a refresh does not retry it for every channel.
                return cached;
            }

            DateTime now = DateTime.UtcNow;

            XmltvGuide? guide = null;
            try
            {
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromMinutes(2));
                using HttpResponseMessage response = await httpClientFactory.CreateClient(NamedClient.Default)
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                Stream body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                await using (body.ConfigureAwait(false))
                {
                    // Copy to memory first: XmlReader reads synchronously, and the guides are a few MB.
                    using MemoryStream buffer = new();
                    await body.CopyToAsync(buffer, timeout.Token).ConfigureAwait(false);
                    buffer.Position = 0;
                    bool gzip = buffer.Length > 2 && buffer.GetBuffer()[0] == 0x1f && buffer.GetBuffer()[1] == 0x8b;
                    using Stream xml = gzip ? new GZipStream(buffer, CompressionMode.Decompress, leaveOpen: true) : buffer;
                    guide = XmltvGuide.Parse(xml, now.AddHours(-12), now.AddDays(8));
                }

                logger.LogInformation("Loaded free channel guide {Url}: {Count} channels", url, guide.ChannelCount);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or System.Xml.XmlException
                                       || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                logger.LogWarning(ex, "Could not load free channel guide {Url}; retrying in 30 minutes", url);
            }

            memoryCache.Set(key, guide, guide is null ? _retryAfterFailure : _cacheDuration);
            return guide;
        }
        finally
        {
            _lock.Release();
        }
    }
}
