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

namespace Jellyfin.Xtream.Service;

/// <summary>
/// One programme from an XMLTV guide.
/// </summary>
/// <param name="Start">The start time (UTC).</param>
/// <param name="End">The end time (UTC).</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description, if any.</param>
/// <param name="Categories">The categories, e.g. "News" or "Movie".</param>
public sealed record XmltvProgramme(DateTime Start, DateTime End, string Title, string? Description, IReadOnlyList<string> Categories);
