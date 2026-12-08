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
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// A parsed XMLTV guide: programmes per channel, findable by channel id or display name.
/// </summary>
public sealed partial class XmltvGuide
{
    // Playlist names that a guide lists under another name (both sides already normalised by NameKeys).
    private static readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal)
    {
        ["tv9telugu"] = "tv9telugunews",
        ["ntvtelugu"] = "ntv",
        ["sungemini"] = "geminitv",
    };

    private readonly Dictionary<string, List<XmltvProgramme>> _programmes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _byName = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the number of channels with at least one programme.
    /// </summary>
    public int ChannelCount => _programmes.Count;

    /// <summary>
    /// Parses an XMLTV document, keeping programmes that end after <paramref name="from"/> and start before <paramref name="to"/>.
    /// </summary>
    /// <param name="stream">The XMLTV stream (not compressed).</param>
    /// <param name="from">Earliest end time to keep (UTC).</param>
    /// <param name="to">Latest start time to keep (UTC).</param>
    /// <returns>The guide.</returns>
    public static XmltvGuide Parse(Stream stream, DateTime from, DateTime to)
    {
        XmltvGuide guide = new();
        Dictionary<string, List<string>> names = new(StringComparer.OrdinalIgnoreCase);
        XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreWhitespace = true, IgnoreComments = true };
        using XmlReader reader = XmlReader.Create(stream, settings);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.Name == "channel")
            {
                string? id = reader.GetAttribute("id");
                using XmlReader sub = reader.ReadSubtree();
                while (sub.Read())
                {
                    if (id is not null && sub.NodeType == XmlNodeType.Element && sub.Name == "display-name")
                    {
                        string name = sub.ReadElementContentAsString();
                        if (!names.TryGetValue(id, out List<string>? list))
                        {
                            names[id] = list = [];
                        }

                        list.Add(name);
                    }
                }
            }
            else if (reader.Name == "programme")
            {
                string? channel = reader.GetAttribute("channel");
                DateTime? start = ParseTime(reader.GetAttribute("start"));
                DateTime? end = ParseTime(reader.GetAttribute("stop"));
                string? title = null;
                string? description = null;
                List<string> categories = [];
                using XmlReader sub = reader.ReadSubtree();
                sub.Read();
                while (!sub.EOF)
                {
                    if (sub.NodeType == XmlNodeType.Element && sub.Depth == 1)
                    {
                        switch (sub.Name)
                        {
                            // Always read the element (that moves the reader on); keep the first one only.
                            case "title":
                                string t = sub.ReadElementContentAsString();
                                title ??= t;
                                continue;
                            case "desc":
                                string d = sub.ReadElementContentAsString();
                                description ??= d;
                                continue;
                            case "category":
                                categories.Add(sub.ReadElementContentAsString());
                                continue;
                        }
                    }

                    sub.Read();
                }

                if (channel is null || start is null || end is null || end <= start || string.IsNullOrWhiteSpace(title)
                    || end <= from || start >= to)
                {
                    continue;
                }

                if (!guide._programmes.TryGetValue(channel, out List<XmltvProgramme>? programmes))
                {
                    guide._programmes[channel] = programmes = [];
                }

                programmes.Add(new XmltvProgramme(start.Value, end.Value, title.Trim(), string.IsNullOrWhiteSpace(description) ? null : description.Trim(), categories));
            }
        }

        foreach (KeyValuePair<string, List<XmltvProgramme>> entry in guide._programmes)
        {
            entry.Value.Sort((a, b) => a.Start.CompareTo(b.Start));
            foreach (string key in NameKeys(entry.Key).Concat(names.GetValueOrDefault(entry.Key, []).SelectMany(NameKeys)))
            {
                guide._byName.TryAdd(key, entry.Key);
            }
        }

        return guide;
    }

    /// <summary>
    /// Finds the programmes for a channel: by exact channel id first, then (optionally) by name.
    /// </summary>
    /// <param name="channelId">The playlist tvg-id, if any.</param>
    /// <param name="name">The channel name from the playlist.</param>
    /// <param name="matchByName">Whether to fall back to matching the name.</param>
    /// <returns>The programmes, or null when the channel is not in the guide.</returns>
    public IReadOnlyList<XmltvProgramme>? Find(string? channelId, string name, bool matchByName)
    {
        if (!string.IsNullOrEmpty(channelId) && _programmes.TryGetValue(channelId, out List<XmltvProgramme>? byId))
        {
            return byId;
        }

        if (matchByName)
        {
            foreach (string key in NameKeys(name))
            {
                if (_byName.TryGetValue(key, out string? id))
                {
                    return _programmes[id];
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Builds the comparable forms of a channel name or guide id: lower case letters and digits only, without
    /// resolution tags like "(1080p)", a trailing country code like ".in", or a trailing "hd".
    /// </summary>
    /// <param name="value">The name or id.</param>
    /// <returns>The keys, most specific first.</returns>
    internal static IEnumerable<string> NameKeys(string value)
    {
        string s = BracketRegex().Replace(value, " ");
        s = CountrySuffixRegex().Replace(s, string.Empty);
        s = NonAlphanumericRegex().Replace(s.ToLowerInvariant(), string.Empty);
        if (s.Length < 3)
        {
            yield break;
        }

        yield return s;
        if (s.EndsWith("hd", StringComparison.Ordinal) && s.Length > 4)
        {
            yield return s[..^2];
        }

        if (_aliases.TryGetValue(s, out string? alias))
        {
            yield return alias;
        }
    }

    /// <summary>
    /// Parses an XMLTV time such as "20261206180000 +0530" to UTC.
    /// </summary>
    /// <param name="value">The time text.</param>
    /// <returns>The UTC time, or null if it cannot be parsed.</returns>
    internal static DateTime? ParseTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < 14
            || !DateTime.TryParseExact(value[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime local))
        {
            return null;
        }

        TimeSpan offset = TimeSpan.Zero;
        string rest = value[14..].Trim();
        if (rest.Length == 5 && (rest[0] == '+' || rest[0] == '-')
            && int.TryParse(rest.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int hours)
            && int.TryParse(rest.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes))
        {
            offset = new TimeSpan(hours, minutes, 0);
            if (rest[0] == '-')
            {
                offset = -offset;
            }
        }

        return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
    }

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]|@\w+$", RegexOptions.CultureInvariant)]
    private static partial Regex BracketRegex();

    [GeneratedRegex(@"\.[a-z]{2}$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex CountrySuffixRegex();

    [GeneratedRegex("[^a-z0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex NonAlphanumericRegex();
}
