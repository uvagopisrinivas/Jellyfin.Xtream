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
/// The Live TV channel access chosen for one Jellyfin user.
/// </summary>
public class UserChannelAccess
{
    /// <summary>
    /// Gets or sets the Jellyfin user id.
    /// </summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets which channels the user can watch.
    /// </summary>
    public ChannelAccess Access { get; set; } = ChannelAccess.Both;

    /// <summary>
    /// Gets or sets a value indicating whether the user can also watch adult (restricted) channels.
    /// Only used with <see cref="ChannelAccess.Both"/>; shown as "All" on the Live TV page.
    /// Older plugin versions ignore this setting.
    /// </summary>
    public bool AllowAdult { get; set; }
}
