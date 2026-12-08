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
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// Picks one rendition from an HLS master playlist. FFmpeg opens every rendition of a master
/// playlist before it starts, so handing it a single rendition makes free channels start faster.
/// </summary>
public static partial class HlsVariantSelector
{
    /// <summary>
    /// The tallest rendition that is picked when several are available.
    /// </summary>
    public const int MaxHeight = 1080;

    /// <summary>
    /// Picks the best rendition up to <see cref="MaxHeight"/> from a master playlist.
    /// </summary>
    /// <param name="playlist">The playlist text.</param>
    /// <param name="baseUri">The URL the playlist was loaded from, for relative rendition URLs.</param>
    /// <returns>The rendition URL, or null when the playlist is not a master playlist with several
    /// renditions, or when renditions need separate audio or video playlists.</returns>
    public static Uri? PickVariant(string playlist, Uri baseUri)
    {
        List<(long Bandwidth, int Height, string Uri)> variants = [];
        bool separateMedia = false;
        string? pending = null;
        foreach (string raw in playlist.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("#EXT-X-MEDIA:", StringComparison.OrdinalIgnoreCase))
            {
                // Alternative audio or video in its own playlist: a single rendition would lose it.
                string type = Attribute(line, "TYPE") ?? string.Empty;
                if ((type.Equals("AUDIO", StringComparison.OrdinalIgnoreCase) || type.Equals("VIDEO", StringComparison.OrdinalIgnoreCase))
                    && Attribute(line, "URI") is not null)
                {
                    separateMedia = true;
                }
            }
            else if (line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase))
            {
                pending = line;
            }
            else if (!line.StartsWith('#') && pending is not null)
            {
                long.TryParse(Attribute(pending, "BANDWIDTH"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long bandwidth);
                int height = 0;
                Match resolution = ResolutionRegex().Match(Attribute(pending, "RESOLUTION") ?? string.Empty);
                if (resolution.Success)
                {
                    height = int.Parse(resolution.Groups[1].Value, CultureInfo.InvariantCulture);
                }

                variants.Add((bandwidth, height, line));
                pending = null;
            }
        }

        if (separateMedia || variants.Count < 2)
        {
            return null;
        }

        // Prefer the tallest rendition up to MaxHeight (unknown height counts as fitting), then the highest
        // bandwidth. If every rendition is taller, take the shortest.
        var fitting = variants.Where(v => v.Height <= MaxHeight).ToList();
        var chosen = fitting.Count > 0
            ? fitting.OrderByDescending(v => v.Height).ThenByDescending(v => v.Bandwidth).First()
            : variants.OrderBy(v => v.Height).ThenBy(v => v.Bandwidth).First();
        return Uri.TryCreate(baseUri, chosen.Uri, out Uri? result) ? result : null;
    }

    private static string? Attribute(string line, string name)
    {
        Match match = Regex.Match(line, $@"[:,]{name}=(""[^""]*""|[^,]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? match.Groups[1].Value.Trim('"') : null;
    }

    [GeneratedRegex(@"^\d+x(\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex ResolutionRegex();
}
