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

namespace Jellyfin.Xtream.Service;

/// <summary>
/// A channel from a free M3U playlist.
/// </summary>
/// <param name="Id">Stable positive id derived from the channel's tvg-id and name.</param>
/// <param name="Name">The channel name.</param>
/// <param name="Url">The stream URL.</param>
/// <param name="LogoUrl">The logo URL, if any.</param>
/// <param name="Headers">HTTP headers required by the stream (user agent, referrer).</param>
/// <param name="Groups">The playlist groups (group-title, split on ';'), e.g. "Kids".</param>
/// <param name="TvgId">The playlist tvg-id (e.g. "CNN.us@SD"), used to find guide data.</param>
public sealed record FreeChannel(int Id, string Name, string Url, string? LogoUrl, IReadOnlyDictionary<string, string> Headers, IReadOnlyList<string> Groups, string? TvgId = null);
