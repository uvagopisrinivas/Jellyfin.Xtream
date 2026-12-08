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
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// Re-applies the per-user Live TV access at startup and every hour, so new users and manual edits
/// of a user's blocked tags are brought back in line with the plugin setting.
/// </summary>
/// <param name="access">Instance of the <see cref="ChannelAccessService"/> class.</param>
public class ChannelAccessTask(ChannelAccessService access) : IScheduledTask
{
    /// <inheritdoc />
    public string Name => "Xtream: apply Live TV user access";

    /// <inheritdoc />
    public string Key => "XtreamApplyChannelAccess";

    /// <inheritdoc />
    public string Description => "Applies the regular / free channel access chosen for each user on the Xtream Live TV page.";

    /// <inheritdoc />
    public string Category => "Live TV";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken) =>
        access.ApplyAsync(cancellationToken);

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() =>
    [
        new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger },
        new TaskTriggerInfo { Type = TaskTriggerInfoType.IntervalTrigger, IntervalTicks = TimeSpan.FromHours(1).Ticks },
    ];
}
