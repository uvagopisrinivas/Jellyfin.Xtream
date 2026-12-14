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

using System.Collections.Generic;
using System.Collections.ObjectModel;
using MediaBrowser.Model.Plugins;

#pragma warning disable CA2227
namespace Jellyfin.Xtream.Configuration;

/// <summary>
/// Plugin configuration.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the base url including protocol and trailing slash.
    /// </summary>
    public string BaseUrl { get; set; } = "https://example.com";

    /// <summary>
    /// Gets or sets the username.
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the password.
    /// </summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the user agent override.
    /// </summary>
    public string UserAgent { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the Catch-up channel is visible.
    /// </summary>
    public bool IsCatchupVisible { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether apps that can play free channels directly (e.g. the TV app) connect
    /// to the channel themselves instead of through the server. Faster channel switching.
    /// </summary>
    public bool FreeChannelsDirectPlay { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the Series channel is visible.
    /// </summary>
    public bool IsSeriesVisible { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Video On-demand channel is visible.
    /// </summary>
    public bool IsVodVisible { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Video On-demand channel is visible.
    /// </summary>
    public bool IsTmdbVodOverride { get; set; } = true;

    /// <summary>
    /// Gets or sets the channels displayed in Live TV.
    /// </summary>
    public SerializableDictionary<int, HashSet<int>> LiveTv { get; set; } = [];

    /// <summary>
    /// Gets or sets the streams displayed in VOD.
    /// </summary>
    public SerializableDictionary<int, HashSet<int>> Vod { get; set; } = [];

    /// <summary>
    /// Gets or sets the streams displayed in Series.
    /// </summary>
    public SerializableDictionary<int, HashSet<int>> Series { get; set; } = [];

    /// <summary>
    /// Gets or sets the channel override configuration for Live TV.
    /// </summary>
    public SerializableDictionary<int, ChannelOverrides> LiveTvOverrides { get; set; } = [];

    /// <summary>
    /// Gets or sets the maximum number of concurrent VOD metadata fetches.
    /// </summary>
    public int VodMaxConcurrency { get; set; } = 75;

    /// <summary>
    /// Gets or sets the preferred audio language ISO 639-2 code (e.g. "tel" for Telugu).
    /// When multiple audio tracks are detected from the stream title, the track matching
    /// this language will be set as the default.
    /// </summary>
    public string PreferredAudioLanguage { get; set; } = "tel";

    /// <summary>
    /// Gets or sets the Live TV category names (comma separated, case-insensitive) whose channels are restricted.
    /// Channels in these categories get <see cref="RestrictedTag"/>, so users who block that tag in
    /// Jellyfin's Parental Control settings cannot see or play them.
    /// </summary>
    public string RestrictedLiveTvCategories { get; set; } = "FOR Adults";

    /// <summary>
    /// Gets or sets the tag added to channels in restricted Live TV categories.
    /// </summary>
    public string RestrictedTag { get; set; } = "xtream-restricted";

    /// <summary>
    /// Gets or sets the free channel categories (M3U playlists, e.g. iptv-org). These channels stream
    /// directly from their own URL and never use the Xtream provider or its connection limit.
    /// No longer used: <see cref="Service.FreeChannelService.DefaultCategories"/> is always used.
    /// Kept so older configuration files still load.
    /// The list must stay empty by default because XmlSerializer appends to an existing list.
    /// </summary>
    public Collection<FreeChannelCategory> FreeChannelCategories { get; set; } = [];

    /// <summary>
    /// Gets or sets the users who can watch more than free channels (Regular only or Both).
    /// Users without an entry get free channels only. The list must stay empty by default because
    /// XmlSerializer appends to it.
    /// </summary>
    public Collection<UserChannelAccess> UserChannelAccess { get; set; } = [];
}
#pragma warning restore CA2227
