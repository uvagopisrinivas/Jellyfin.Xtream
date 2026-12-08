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
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// A live stream that Jellyfin's FFmpeg reads straight from the source URL.
/// </summary>
/// <remarks>
/// Used for free M3U channels, which are often HLS playlists. Those cannot be byte-copied like the
/// Xtream restream, so this class deliberately does not implement <see cref="IDirectStreamProvider"/>:
/// Jellyfin then opens <see cref="MediaSourceInfo.Path"/> itself, like its built-in M3U tuner does.
/// </remarks>
public sealed class DirectUrlLiveSource : ILiveStream
{
    /// <summary>
    /// The tuner host id for free channels.
    /// </summary>
    public const string TunerHost = "Xtream-FreeChannels";

    /// <summary>
    /// Initializes a new instance of the <see cref="DirectUrlLiveSource"/> class.
    /// </summary>
    /// <param name="mediaSource">The media source pointing at the channel URL.</param>
    public DirectUrlLiveSource(MediaSourceInfo mediaSource)
    {
        MediaSource = mediaSource;
        OriginalStreamId = mediaSource.Id;
        UniqueId = Guid.NewGuid().ToString("N");
    }

    /// <inheritdoc />
    public int ConsumerCount { get; set; }

    /// <inheritdoc />
    public string OriginalStreamId { get; set; }

    /// <inheritdoc />
    public string TunerHostId => TunerHost;

    /// <inheritdoc />
    public bool EnableStreamSharing => true;

    /// <inheritdoc />
    public MediaSourceInfo MediaSource { get; set; }

    /// <inheritdoc />
    public string UniqueId { get; }

    /// <inheritdoc />
    public Task Open(CancellationToken openCancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task Close() => Task.CompletedTask;

    /// <inheritdoc />
    public Stream GetStream() =>
        throw new NotSupportedException("Free channels are read by FFmpeg directly from their URL.");

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
