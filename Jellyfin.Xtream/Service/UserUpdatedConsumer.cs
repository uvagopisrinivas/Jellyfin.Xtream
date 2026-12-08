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
using System.Threading.Tasks;
using Jellyfin.Data.Events.Users;
using MediaBrowser.Controller.Events;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// Keeps the Live TV page's Channel access setting in step with the blocked tags when an administrator changes a
/// user's tags in Users &gt; Parental Control. Jellyfin raises this event when a user's policy is saved (and on
/// rename); it waits for this handler, so the setting is updated before the save returns. The plugin's own tag
/// updates do not raise this event, so there is no loop.
/// </summary>
/// <param name="access">Instance of the <see cref="ChannelAccessService"/> class.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
public class UserUpdatedConsumer(ChannelAccessService access, ILogger<UserUpdatedConsumer> logger) : IEventConsumer<UserUpdatedEventArgs>
{
    /// <inheritdoc />
    public async Task OnEvent(UserUpdatedEventArgs eventArgs)
    {
        try
        {
            if (eventArgs?.Argument is not null)
            {
                await access.SyncFromTagsAsync(eventArgs.Argument).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // Never fail saving a user because of the plugin.
            logger.LogWarning(ex, "Could not update Live TV access from the user's tags");
        }
    }
}
