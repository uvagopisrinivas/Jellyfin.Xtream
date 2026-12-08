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
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// A live stream implementation that can be restreamed.
/// </summary>
/// <remarks>
/// Some providers close live connections after a fixed time (observed: about 2 minutes) even though
/// the channel is still live. The pump loop reconnects immediately when that happens and keeps writing
/// into the same buffer, so readers (FFmpeg) only see a short pause instead of a stream that never
/// resumes. Only whole 188-byte MPEG-TS packets are written, so a packet cut off at a disconnect is
/// dropped instead of corrupting the spliced stream. The previous connection is always closed before a
/// new one is opened, so the restream never holds more than one provider connection.
/// </remarks>
public class Restream : ILiveStream, IDirectStreamProvider, IDisposable
{
    /// <summary>
    /// The global constant for the restream tuner host.
    /// </summary>
    public const string TunerHost = "Xtream-Restream";

    private const int TsPacketSize = 188;
    private const byte TsSyncByte = 0x47;
    private const int MaxQuickFailures = 8;
    private const int MaxUnsyncedBytes = 1024 * 1024;

    // A connection that delivered at least this much video was a real stream, however short it lasted.
    private const long HealthyConnectionBytes = 1024 * 1024;

    private static readonly TimeSpan _openTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _stallTimeout = TimeSpan.FromSeconds(10);

    private static readonly HttpStatusCode[] _redirects = [
        HttpStatusCode.Moved,
        HttpStatusCode.MovedPermanently,
        HttpStatusCode.PermanentRedirect,
        HttpStatusCode.Redirect,
    ];

    private readonly WrappedBufferStream _buffer;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _tokenSource;
    private readonly string _url;
    private readonly object _pumpLock = new();

    private Task? _pumpTask;
    private HttpResponseMessage? _currentResponse;
    private volatile bool _closed;

    /// <summary>
    /// Initializes a new instance of the <see cref="Restream"/> class.
    /// </summary>
    /// <param name="appHost">Instance of the <see cref="IServerApplicationHost"/> interface.</param>
    /// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
    /// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
    /// <param name="mediaSource">The media which must be restreamed.</param>
    public Restream(IServerApplicationHost appHost, IHttpClientFactory httpClientFactory, ILogger logger, MediaSourceInfo mediaSource)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        MediaSource = mediaSource;

        _buffer = new WrappedBufferStream(16 * 1024 * 1024); // 16MiB
        _tokenSource = new CancellationTokenSource();

        OriginalStreamId = MediaSource.Id;
        UniqueId = Guid.NewGuid().ToString();

        _url = MediaSource.Path;
        string path = $"/LiveTv/LiveStreamFiles/{UniqueId}/stream.ts";
        MediaSource.Path = appHost.GetSmartApiUrl(IPAddress.Any) + path;
        MediaSource.EncoderPath = appHost.GetApiUrlForLocalAccess() + path;
        MediaSource.Protocol = MediaProtocol.Http;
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
    public string UniqueId { get; init; }

    private bool IsPumpRunning
    {
        get
        {
            lock (_pumpLock)
            {
                return _pumpTask is { IsCompleted: false };
            }
        }
    }

    /// <inheritdoc />
    public async Task Open(CancellationToken openCancellationToken)
    {
        if (_closed)
        {
            return;
        }

        if (IsPumpRunning)
        {
            _logger.LogWarning("Restream for channel {ChannelId} is already open.", MediaSource.Id);
            return;
        }

        _logger.LogInformation("Starting restream for channel {ChannelId}.", MediaSource.Id);

        // Open the first connection here so a provider error is reported to Jellyfin right away.
        Stream source = await OpenSourceAsync(openCancellationToken).ConfigureAwait(false);

        lock (_pumpLock)
        {
            if (_closed || _pumpTask is { IsCompleted: false })
            {
                DisposeCurrentSource();
                return;
            }

            CancellationToken token = _tokenSource.Token;
            _pumpTask = Task.Run(() => PumpLoopAsync(source, token), CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task Close()
    {
        _closed = true;
        await _tokenSource.CancelAsync().ConfigureAwait(false);

        // Unblocks a pending read on the provider connection.
        DisposeCurrentSource();

        Task? pump;
        lock (_pumpLock)
        {
            pump = _pumpTask;
        }

        if (pump != null)
        {
            await pump.ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Stream GetStream()
    {
        if (!_closed && !IsPumpRunning)
        {
            _logger.LogWarning("Restream for channel {ChannelId} was not opened.", MediaSource.Id);
            _ = Open(CancellationToken.None);
        }

        _logger.LogInformation("Opening restream {Count} for channel {ChannelId}.", ConsumerCount, MediaSource.Id);
        return new WrappedBufferReadStream(_buffer);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Disposes the fields.
    /// </summary>
    /// <param name="disposing">Whether or not to dispose.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closed = true;
            _tokenSource.Cancel();
            DisposeCurrentSource();
            _buffer.Dispose();
            _tokenSource.Dispose();
        }
    }

    private static int FindPacketStart(byte[] data, int length)
    {
        // A packet start is a sync byte that is followed by another sync byte one packet later.
        for (int i = 0; i + TsPacketSize < length; i++)
        {
            if (data[i] == TsSyncByte && data[i + TsPacketSize] == TsSyncByte)
            {
                return i;
            }
        }

        return -1;
    }

    private async Task<Stream> OpenSourceAsync(CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_openTimeout);

        HttpClient client = _httpClientFactory.CreateClient(NamedClient.Default);
        HttpResponseMessage response = await client
            .GetAsync(_url, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
        _logger.LogDebug("Stream for channel {ChannelId} using url {Url}", MediaSource.Id, _url);

        try
        {
            // Handle a manual redirect in the case of a HTTPS to HTTP downgrade.
            if (_redirects.Contains(response.StatusCode))
            {
                Uri? location = response.Headers.Location;
                _logger.LogDebug("Stream for channel {ChannelId} redirected to url {Url}", MediaSource.Id, location);
                response.Dispose();
                response = await client
                    .GetAsync(location, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                    .ConfigureAwait(false);
            }

            // An error page must never be written into the video buffer.
            response.EnsureSuccessStatusCode();

            Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            Interlocked.Exchange(ref _currentResponse, response)?.Dispose();
            return stream;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Writes into the in-memory ring buffer. This is a plain array copy, so it is kept synchronous.
    /// </summary>
    private void WriteToBuffer(byte[] data, int offset, int count) => _buffer.Write(data, offset, count);

    private void DisposeCurrentSource()
    {
        Interlocked.Exchange(ref _currentResponse, null)?.Dispose();
    }

    private async Task PumpLoopAsync(Stream? source, CancellationToken cancellationToken)
    {
        string channelId = MediaSource.Id;
        int connection = 0;
        int quickFailures = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            DateTime started = DateTime.UtcNow;
            long bytes = 0;
            string reason;

            try
            {
                source ??= await OpenSourceAsync(cancellationToken).ConfigureAwait(false);
                connection++;
                if (connection > 1)
                {
                    _logger.LogInformation("Restream for channel {ChannelId} reconnected (connection {Connection}).", channelId, connection);
                }

                bytes = await CopyPacketsAsync(source, cancellationToken).ConfigureAwait(false);
                reason = "closed by provider";
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TimeoutException or OperationCanceledException)
            {
                reason = ex.Message;
            }
            finally
            {
                // Always release the provider connection before opening the next one.
                DisposeCurrentSource();
                source = null;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            TimeSpan lasted = DateTime.UtcNow - started;
            _logger.LogInformation(
                "Restream source for channel {ChannelId} ended after {Seconds:F0}s ({Bytes} bytes): {Reason}.",
                channelId,
                lasted.TotalSeconds,
                bytes,
                reason);

            // Never keep a provider connection open for a stream nobody is watching.
            if (ConsumerCount <= 0)
            {
                _logger.LogInformation("Restream for channel {ChannelId} has no viewers; not reconnecting.", channelId);
                break;
            }

            // Only connections that delivered (almost) nothing count as failures; those back off.
            // Anything that carried video reconnects immediately so playback is not interrupted.
            quickFailures = bytes < HealthyConnectionBytes ? quickFailures + 1 : 0;
            if (quickFailures >= MaxQuickFailures)
            {
                _logger.LogWarning(
                    "Restream for channel {ChannelId} failed {Count} times in a row without receiving video; giving up.",
                    channelId,
                    quickFailures);
                break;
            }

            if (quickFailures > 0)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(5, quickFailures)), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        _logger.LogInformation("Restream for channel {ChannelId} finished after {Connections} connection(s).", channelId, connection);
    }

    private async Task<long> CopyPacketsAsync(Stream source, CancellationToken cancellationToken)
    {
        byte[] chunk = new byte[(64 * 1024) + TsPacketSize];
        int carry = 0;
        bool synced = false;
        long unsynced = 0;
        long total = 0;

        while (true)
        {
            int read;
            using (CancellationTokenSource stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                stall.CancelAfter(_stallTimeout);
                try
                {
                    read = await source.ReadAsync(chunk.AsMemory(carry, chunk.Length - carry), stall.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"no data for {_stallTimeout.TotalSeconds:F0}s");
                }
            }

            if (read == 0)
            {
                // A trailing partial packet is dropped on purpose.
                return total;
            }

            int available = carry + read;
            int start = 0;

            if (!synced)
            {
                start = FindPacketStart(chunk, available);
                if (start < 0)
                {
                    unsynced += read;
                    if (unsynced > MaxUnsyncedBytes)
                    {
                        // Not MPEG-TS (or unrecognised): pass the data through unchanged, like the original restream.
                        _logger.LogWarning("Restream for channel {ChannelId} is not MPEG-TS; passing data through unaligned.", MediaSource.Id);
                        WriteToBuffer(chunk, 0, available);
                        total += available;
                        await source.CopyToAsync(_buffer, cancellationToken).ConfigureAwait(false);
                        return total;
                    }

                    // Keep the tail in case a packet start spans the next read.
                    int keep = Math.Min(available, TsPacketSize);
                    Buffer.BlockCopy(chunk, available - keep, chunk, 0, keep);
                    carry = keep;
                    continue;
                }

                synced = true;
            }

            int whole = (available - start) / TsPacketSize * TsPacketSize;
            if (whole > 0)
            {
                WriteToBuffer(chunk, start, whole);
                total += whole;
            }

            int rest = available - start - whole;
            if (rest > 0)
            {
                Buffer.BlockCopy(chunk, start + whole, chunk, 0, rest);
            }

            carry = rest;
        }
    }
}
