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
/// The regular, free and adult restriction tags are kept in sync with each user's access level (default
/// Free only); every other blocked tag a user has is left unchanged. Only "All" allows adult channels.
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
    /// Gets the configured access for a user. Users without an entry, administrators included, get
    /// <see cref="ChannelAccess.FreeOnly"/>.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The access.</returns>
    public static ChannelAccess GetAccess(User user) => GetEntry(user)?.Access ?? ChannelAccess.FreeOnly;

    /// <summary>
    /// Gets the configured entry for a user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The entry, or null when the user has none.</returns>
    public static UserChannelAccess? GetEntry(User user) =>
        Plugin.Instance.Configuration.UserChannelAccess
            .FirstOrDefault(a => a is not null && Guid.TryParse(a.UserId, out Guid id) && id == user.Id);

    /// <summary>
    /// Reads the Channel access level from a user's blocked tags (the reverse of <see cref="Desired"/>).
    /// </summary>
    /// <param name="blockedTags">The user's blocked tags.</param>
    /// <param name="restrictedTag">The adult restriction tag; empty when adult channels are not restricted.</param>
    /// <returns>The level and whether adult channels are allowed, or null when the tags match no level.</returns>
    public static (ChannelAccess Access, bool AllowAdult)? FromTags(string[]? blockedTags, string? restrictedTag)
    {
        string[] tags = blockedTags ?? [];
        string restricted = (restrictedTag ?? string.Empty).Trim();
        bool Has(string tag) => tags.Any(t => string.Equals(t?.Trim(), tag, StringComparison.OrdinalIgnoreCase));
        bool regular = Has(RegularTag);
        bool free = Has(FreeTag);
        bool adultBlocked = restricted.Length == 0 || Has(restricted);
        return (regular, free, adultBlocked) switch
        {
            (false, false, false) => (ChannelAccess.Both, true),
            (false, false, true) => (ChannelAccess.Both, false),
            (true, false, true) => (ChannelAccess.FreeOnly, false),
            (false, true, true) => (ChannelAccess.RegularOnly, false),
            _ => null,
        };
    }

    /// <summary>
    /// Updates the user's Channel access setting to match their blocked tags, after an administrator changed the
    /// tags in Parental Control. Saves the plugin settings without starting a guide or channel refresh.
    /// Tags that match no level leave the setting unchanged; the next apply restores them.
    /// </summary>
    /// <param name="user">The user, with the tags just saved.</param>
    /// <returns>A task that completes when the setting is saved.</returns>
    public async Task SyncFromTagsAsync(User user)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            PluginConfiguration config = Plugin.Instance.Configuration;
            (ChannelAccess Access, bool AllowAdult)? fromTags = FromTags(user.GetPreference(PreferenceKind.BlockedTags), config.RestrictedTag);
            if (fromTags is not { } wanted)
            {
                logger.LogWarning(
                    "Blocked tags of {User} match no Live TV access level; keeping the current setting. The tags are restored at the next apply.",
                    user.Username);
                return;
            }

            ChannelAccess current = GetAccess(user);
            bool currentAdult = current == ChannelAccess.Both && GetEntry(user)?.AllowAdult == true;
            if (current == wanted.Access && currentAdult == wanted.AllowAdult)
            {
                return;
            }

            // Change the settings in place: the same object keeps the channel cache key, so nothing is re-fetched.
            foreach (UserChannelAccess stale in config.UserChannelAccess
                .Where(a => a is null || (Guid.TryParse(a.UserId, out Guid id) && id == user.Id))
                .ToList())
            {
                config.UserChannelAccess.Remove(stale);
            }

            if (wanted.Access != ChannelAccess.FreeOnly)
            {
                config.UserChannelAccess.Add(new UserChannelAccess
                {
                    UserId = user.Id.ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                    Access = wanted.Access,
                    AllowAdult = wanted.AllowAdult,
                });
            }

            Plugin.Instance.SaveConfiguration();
            logger.LogInformation(
                "Live TV access for {User} changed to {Access}{Adult} from Parental Control.",
                user.Username,
                wanted.Access,
                wanted.AllowAdult ? " with adult channels" : string.Empty);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Sets one user's blocked tags to match their configured access, on the given user object.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>A task that completes when the user is saved.</returns>
    public async Task ApplyToUserAsync(User user)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            string restrictedTag = (Plugin.Instance.Configuration.RestrictedTag ?? string.Empty).Trim();
            ChannelAccess access = GetAccess(user);
            bool allowAdult = access == ChannelAccess.Both && GetEntry(user)?.AllowAdult == true;
            string[] current = user.GetPreference(PreferenceKind.BlockedTags);
            string[] wanted = Desired(current, access, allowAdult, restrictedTag);
            if (current.SequenceEqual(wanted, StringComparer.Ordinal))
            {
                return;
            }

            user.SetPreference(PreferenceKind.BlockedTags, wanted);
            await userManager.UpdateUserAsync(user).ConfigureAwait(false);
            logger.LogInformation("Live TV access for new user {User} set to {Access}.", user.Username, access);
        }
        finally
        {
            _lock.Release();
        }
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
            string restrictedTag = (Plugin.Instance.Configuration.RestrictedTag ?? string.Empty).Trim();
            foreach (User user in GetUsers())
            {
                cancellationToken.ThrowIfCancellationRequested();
                ChannelAccess access = GetAccess(user);
                bool allowAdult = access == ChannelAccess.Both && GetEntry(user)?.AllowAdult == true;
                string[] current = user.GetPreference(PreferenceKind.BlockedTags);
                string[] wanted = Desired(current, access, allowAdult, restrictedTag);
                if (current.SequenceEqual(wanted, StringComparer.Ordinal))
                {
                    continue;
                }

                user.SetPreference(PreferenceKind.BlockedTags, wanted);
                await userManager.UpdateUserAsync(user).ConfigureAwait(false);
                changed++;
                logger.LogInformation("Live TV access for {User} set to {Access}{Adult}.", user.Username, access, allowAdult ? " with adult channels" : string.Empty);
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
    /// Computes the blocked tags for an access level. Other tags are kept; only the regular, free and adult
    /// restriction tags are set. Adult channels are blocked unless the level is "All"
    /// (<see cref="ChannelAccess.Both"/> with <paramref name="allowAdult"/>).
    /// </summary>
    /// <param name="current">The user's current blocked tags.</param>
    /// <param name="access">The access level.</param>
    /// <param name="allowAdult">Whether adult channels are allowed (only with <see cref="ChannelAccess.Both"/>).</param>
    /// <param name="restrictedTag">The adult restriction tag; empty to leave it alone.</param>
    /// <returns>The blocked tags the user should have.</returns>
    public static string[] Desired(string[] current, ChannelAccess access, bool allowAdult, string? restrictedTag)
    {
        string restricted = (restrictedTag ?? string.Empty).Trim();
        bool Owned(string t) =>
            string.Equals(t, RegularTag, StringComparison.OrdinalIgnoreCase)
            || string.Equals(t, FreeTag, StringComparison.OrdinalIgnoreCase)
            || (restricted.Length > 0 && string.Equals(t, restricted, StringComparison.OrdinalIgnoreCase));

        List<string> tags = (current ?? []).Where(t => !Owned(t)).ToList();
        switch (access)
        {
            case ChannelAccess.RegularOnly:
                tags.Add(FreeTag);
                break;
            case ChannelAccess.FreeOnly:
                tags.Add(RegularTag);
                break;
        }

        if (!(allowAdult && access == ChannelAccess.Both) && restricted.Length > 0)
        {
            tags.Add(restricted);
        }

        return tags.ToArray();
    }
}
