// Copyright (C) 2022  Kevin Jilissen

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
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Xtream.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Xtream.Service;

/// <summary>
/// Applies the per-user Live TV channel access (both, regular only, free only) as Jellyfin blocked tags.
/// Only the two tags owned by this class are ever added or removed; every other blocked tag a user has,
/// including the adult restriction tag, is left unchanged.
/// </summary>
/// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
/// <param name="logger">Instance of the <see cref="ILogger"/> interface.</param>
public sealed class ChannelAccessService(IUserManager userManager, ILogger<ChannelAccessService> logger) : IDisposable
{
    /// <summary>
    /// The tag on every provider Live TV channel.
    /// </summary>
    public const string RegularTag = "xtream-regular";

    /// <summary>
    /// The tag on every free channel.
    /// </summary>
    public const string FreeTag = "xtream-free";

    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>
    /// Gets all Jellyfin users. Works on Jellyfin 10.11 (Users property) and 12.x (GetUsers method):
    /// the plugin is compiled against 10.11, where 12.x removed the property.
    /// </summary>
    /// <returns>The users.</returns>
    public IReadOnlyList<User> GetUsers()
    {
        Type type = userManager.GetType();
        MethodInfo? method = type.GetMethod("GetUsers", Type.EmptyTypes);
        object? result = method is not null
            ? method.Invoke(userManager, null)
            : type.GetProperty("Users")?.GetValue(userManager);
        return result is IEnumerable items ? items.OfType<User>().ToList() : [];
    }

    /// <summary>
    /// Gets the configured access for a user. Users without an entry get <see cref="ChannelAccess.Both"/>
    /// when they are an administrator, otherwise <see cref="ChannelAccess.FreeOnly"/>.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The access.</returns>
    public static ChannelAccess GetAccess(User user)
    {
        UserChannelAccess? entry = Plugin.Instance.Configuration.UserChannelAccess
            .FirstOrDefault(a => Guid.TryParse(a.UserId, out Guid id) && id == user.Id);
        return entry?.Access
            ?? (user.HasPermission(PermissionKind.IsAdministrator) ? ChannelAccess.Both : ChannelAccess.FreeOnly);
    }

    /// <summary>
    /// Updates every user's blocked tags to match their configured access.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when all users are updated.</returns>
    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            int changed = 0;
            foreach (User user in GetUsers())
            {
                cancellationToken.ThrowIfCancellationRequested();
                ChannelAccess access = GetAccess(user);
                string[] current = user.GetPreference(PreferenceKind.BlockedTags);
                string[] wanted = Desired(current, access);
                if (current.SequenceEqual(wanted, StringComparer.Ordinal))
                {
                    continue;
                }

                user.SetPreference(PreferenceKind.BlockedTags, wanted);
                await userManager.UpdateUserAsync(user).ConfigureAwait(false);
                changed++;
                logger.LogInformation("Live TV access for {User} set to {Access}.", user.Username, access);
            }

            if (changed > 0)
            {
                logger.LogInformation("Updated Live TV access for {Count} user(s).", changed);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();

    /// <summary>
    /// Computes the blocked tags for an access level: other tags are kept, only the two owned tags change.
    /// </summary>
    /// <param name="current">The user's current blocked tags.</param>
    /// <param name="access">The access level.</param>
    /// <returns>The blocked tags the user should have.</returns>
    public static string[] Desired(string[] current, ChannelAccess access)
    {
        List<string> tags = current
            .Where(t => !string.Equals(t, RegularTag, StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(t, FreeTag, StringComparison.OrdinalIgnoreCase))
            .ToList();
        switch (access)
        {
            case ChannelAccess.RegularOnly:
                tags.Add(FreeTag);
                break;
            case ChannelAccess.FreeOnly:
                tags.Add(RegularTag);
                break;
        }

        return tags.ToArray();
    }
}
