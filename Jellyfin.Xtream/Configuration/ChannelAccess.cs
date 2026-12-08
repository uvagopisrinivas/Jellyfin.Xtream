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
/// Which Live TV channels a user can watch. "All" in the UI is <see cref="Both"/> with
/// <see cref="UserChannelAccess.AllowAdult"/>; it is not a value here, because a plugin version that does not
/// know a value fails to read the configuration file and Jellyfin then resets every plugin setting.
/// </summary>
public enum ChannelAccess
{
    /// <summary>
    /// Provider channels and free channels, without adult channels ("Regular &amp; free").
    /// </summary>
    Both = 0,

    /// <summary>
    /// Provider channels only, without adult channels ("Regular").
    /// </summary>
    RegularOnly = 1,

    /// <summary>
    /// Free channels only ("Free"). The default.
    /// </summary>
    FreeOnly = 2,
}
