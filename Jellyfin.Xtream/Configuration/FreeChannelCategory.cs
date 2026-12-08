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

namespace Jellyfin.Xtream.Configuration;

/// <summary>
/// A category of free channels built from M3U playlists.
/// A channel is listed when it comes from one of the playlists, its group matches one of the
/// groups (if any are set) and its name contains one of the keywords (if any are set).
/// </summary>
public class FreeChannelCategory
{
    /// <summary>
    /// The id of the first category. Provider category ids are far smaller.
    /// </summary>
    public const int FirstId = 2_000_000_000;

    /// <summary>
    /// Gets or sets the category id. It is stored so selections survive renaming and reordering.
    /// </summary>
    public int Id { get; set; } = FirstId;

    /// <summary>
    /// Gets or sets the category name shown on the Live TV page.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the M3U playlist URLs, one per line or comma separated.
    /// </summary>
    public string Playlists { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the comma separated playlist groups (group-title, e.g. "Kids"). Empty allows every group.
    /// </summary>
    public string Groups { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the comma separated keywords a channel name must contain (whole words,
    /// case-insensitive). Empty allows every name.
    /// </summary>
    public string Keywords { get; set; } = string.Empty;
}
