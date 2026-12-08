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
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Events.Users;
using MediaBrowser.Controller.Events;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// Applies Live TV access and the adult restriction tag to a newly created user straight away.
/// Jellyfin waits for this handler before it returns the new user to the dashboard, and the tags are set on that
/// same user object, so the dashboard's New user page gets them in the user's policy and keeps them when it saves
/// the policy right after creating the user. A second run 30 seconds later is a safety net for clients that save
/// an older copy of the policy.
/// </summary>
/// <param name="access">Instance of the <see cref="ChannelAccessService"/> class.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
public class UserCreatedConsumer(ChannelAccessService access, ILogger<UserCreatedConsumer> logger) : IEventConsumer<UserCreatedEventArgs>
{
    /// <inheritdoc />
    public async Task OnEvent(UserCreatedEventArgs eventArgs)
    {
        try
        {
            if (eventArgs?.Argument is not null)
            {
                await access.ApplyToUserAsync(eventArgs.Argument).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // Never fail user creation because of the plugin.
            logger.LogWarning(ex, "Could not apply Live TV access to the new user; retrying shortly");
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
                await access.ApplyAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not apply Live TV access for a new user; the hourly run will retry");
            }
        });
    }
}
