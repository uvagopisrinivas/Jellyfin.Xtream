# Jellyfin.Xtream
![GitHub Downloads (all assets, all releases)](https://img.shields.io/github/downloads/uvagopisrinivas/Jellyfin.Xtream/total)
![GitHub Downloads (all assets, latest release)](https://img.shields.io/github/downloads/uvagopisrinivas/Jellyfin.Xtream/latest/total)
![GitHub commits since latest release](https://img.shields.io/github/commits-since/uvagopisrinivas/Jellyfin.Xtream/latest)
![Dynamic YAML Badge](https://img.shields.io/badge/dynamic/yaml?url=https%3A%2F%2Fraw.githubusercontent.com%2Fuvagopisrinivas%2FJellyfin.Xtream%2Frefs%2Fheads%2Fmaster%2Fbuild.yaml&query=targetAbi&label=Jellyfin%20ABI)
![Dynamic YAML Badge](https://img.shields.io/badge/dynamic/yaml?url=https%3A%2F%2Fraw.githubusercontent.com%2Fuvagopisrinivas%2FJellyfin.Xtream%2Frefs%2Fheads%2Fmaster%2Fbuild.yaml&query=framework&label=.NET%20framework)

> **Author and maintainer:** [Uva Gopi Srinivas Kondisetty](https://github.com/uvagopisrinivas). Most of the plugin has been rewritten here: Jellyfin 12 support, live TV auto-reconnect, free channels with guide data, per-user channel access and more. Based on the original [Jellyfin.Xtream](https://github.com/Kevinjil/Jellyfin.Xtream) by Kevin Jilissen.

The Jellyfin.Xtream plugin can be used to integrate the content provided by an [Xtream-compatible API](https://xtream-ui.org/api-xtreamui-xtreamcode/) in your [Jellyfin](https://jellyfin.org/) instance.

## Table of Contents

- [Bug Fixes in This Fork](#bug-fixes-in-this-fork)
- [Installation](#installation)
- [Configuration](#configuration)
- [Deployment (Docker)](#deployment-docker)
- [Development](#development)
- [Known Problems](#known-problems)
- [Troubleshooting](#troubleshooting)

## Bug Fixes in This Fork

This fork includes fixes for the following issues:

- **Series Episodes Disappearing**: Fixed episodes disappearing when the last episode of a season is watched
- **All Seasons Marked as Watched**: Fixed incorrect "watched" status showing for all seasons
- **VOD Duration Tracking**: Fixed VOD movies being marked as complete after only a few seconds of playback
- **Season Model Mapping**: Fixed incorrect JSON property mappings causing seasons not to load
- **JSON Deserialization**: Added support for non-standard Xtream providers that return objects instead of arrays
- **Crash Prevention**: Added defensive checks to prevent crashes from missing season data

See [BUGFIX_SUMMARY.md](BUGFIX_SUMMARY.md) for detailed technical information about the fixes.

## Installation

The plugin can be installed using a custom plugin repository.
To add the repository, follow these steps:

1. Open your admin dashboard and navigate to `Plugins`.
1. Select the `Repositories` tab on the top of the page.
1. Click the `+` symbol to add a repository.
1. Enter `Jellyfin.Xtream` as the repository name.
1. Enter `https://uvagopisrinivas.github.io/Jellyfin.Xtream/repository.json` as the repository url (or use the original: [`https://kevinjil.github.io/Jellyfin.Xtream/repository.json`](https://kevinjil.github.io/Jellyfin.Xtream/repository.json)).
1. Click save.

**Alternative:** Download the latest release directly from the [Releases page](https://github.com/uvagopisrinivas/Jellyfin.Xtream/releases) and manually install the DLL.

To install or update the plugin, follow these steps:

1. Open your admin dashboard and navigate to `Plugins`.
1. Select the `Catalog` tab on the top of the page.
1. Under `Live TV`, select `Jellyfin Xtream`.
1. (Optional) Select the desired plugin version.
1. Click `Install`.
1. Restart your Jellyfin server to complete the installation.

## Configuration

The plugin requires connection information for an [Xtream-compatible API](https://xtream-ui.org/api-xtreamui-xtreamcode/).
The following credentials should be set correctly in the `Credentials` plugin configuration tab on the admin dashboard.

| Property | Description                                                                               |
| -------- | ----------------------------------------------------------------------------------------- |
| Base URL | The URL of the API endpoint excluding the trailing slash, including protocol (http/https) |
| Username | The username used to authenticate to the API                                              |
| Password | The password used to authenticate to the API                                              |

### Live TV

1. Open the `Live TV` configuration tab.
1. Select the categories, or individual channels within categories, you want to be available.
1. Click `Save` on the bottom of the page.
1. Open the `TV Overrides` configuration tab.
1. Modify the channel numbers, names, and icons if desired.
1. Click `Save` on the bottom of the page.

### Video On-Demand

1. Open the `Video On-Demand` configuration tab.
1. Enable `Show this channel to users`.
1. Select the categories, or individual videos within categories, you want to be available.
1. Click `Save` on the bottom of the page.

### Series

1. Open the `Series` configuration tab.
1. Enable `Show this channel to users`.
1. Select the categories, or individual series within categories, you want to be available.
1. Click `Save` on the bottom of the page.

### TV Catchup
1. Open the `Live TV` configuration tab.
1. Enable `Show the catch-up channel to users`.
1. Click `Save` on the bottom of the page.

## Deployment (Docker)

If you're running Jellyfin in Docker, follow these steps to deploy the plugin:

### Prerequisites

- SSH access to your server
- Jellyfin running in Docker container
- Plugin directory mounted as volume

### Quick Deployment

```bash
#!/bin/bash
VERSION="0.9.53"
PLUGIN_DIR="/srv/nvme-appdata/configs/jellyfin/config/plugins/Jellyfin.Xtream_5d774c35-8567-46d3-a950-9bb8227a0c5d"

cd /tmp
rm -f Jellyfin.Xtream.dll
wget "https://github.com/uvagopisrinivas/Jellyfin.Xtream/releases/download/v${VERSION}/Jellyfin.Xtream.dll"
docker stop jellyfin
rm -rf "$PLUGIN_DIR"
mkdir -p "$PLUGIN_DIR"
cp /tmp/Jellyfin.Xtream.dll "$PLUGIN_DIR/"
cat > "$PLUGIN_DIR/meta.json" << EOF
{"Name": "Jellyfin Xtream","Guid": "5d774c35-8567-46d3-a950-9bb8227a0c5d","Version": "${VERSION}.0","TargetAbi": "10.11.0.0","Framework": "net9.0","Overview": "Stream content from an Xtream-compatible server.","Description": "Stream Live IPTV, Video On-Demand, and Series from an Xtream-compatible server using this plugin.","Category": "LiveTV","Owner": "uvagopisrinivas"}
EOF
chown -R 1000:100 "$PLUGIN_DIR"
docker start jellyfin
sleep 20
docker logs jellyfin --tail 50 | grep "Jellyfin Xtream"
```

> **Note:** Adjust `PLUGIN_DIR` to match your Docker volume mapping. The `meta.json` is required for Jellyfin to recognize the plugin.

### Finding Your Plugin Directory

Your plugin directory depends on your Docker volume mapping. Common locations:

```bash
# Check your container's volume mounts
docker inspect your-jellyfin-container | grep -A 10 Mounts

# Common paths:
# /config/plugins/
# /var/lib/jellyfin/plugins/
# /MediaServer/jellyfin/config/plugins/
```

### Verify Installation

1. Open Jellyfin Dashboard → Plugins
2. Check that "Jellyfin Xtream" shows the correct version
3. Check logs: `docker logs your-jellyfin-container --tail 100`

## Development

### Building from Source

**Requirements:**
- .NET 9.0 SDK
- Git

**Build Steps:**

```bash
# Clone repository
git clone https://github.com/uvagopisrinivas/Jellyfin.Xtream.git
cd Jellyfin.Xtream

# Build
dotnet build Jellyfin.Xtream.sln --configuration Release

# Output DLL location
# Jellyfin.Xtream/bin/Release/net9.0/Jellyfin.Xtream.dll
```

### Testing API Responses

Use the included test script to verify Xtream API connectivity:

```bash
# Edit test_xtream_api.sh and add your credentials
./test_xtream_api.sh

# Or test manually
curl "http://your-provider:port/player_api.php?username=USER&password=PASS&action=get_series_categories"
```

### Version Management

Update version in three places before release:

1. `Jellyfin.Xtream/Jellyfin.Xtream.csproj` - `<AssemblyVersion>` and `<FileVersion>`
2. `build.yaml` - `version: "0.9.X.0"`
3. `README.md` - `VERSION="0.9.X"` in deploy script, and add entry to Version History

### Creating a Release

Every release requires updating code, creating a GitHub Release, updating the plugin repository manifest, and deploying to your server. Follow all steps below.

#### Step 1: Update Version Numbers

Update version in three places:

1. `Jellyfin.Xtream/Jellyfin.Xtream.csproj` - `<AssemblyVersion>` and `<FileVersion>`
2. `build.yaml` - `version: "0.9.X.0"`
3. `README.md` - `VERSION="0.9.X"` in deploy script, and add entry to Version History

#### Step 2: Build, Commit, Tag, and Push

```bash
dotnet build -c Release Jellyfin.Xtream/Jellyfin.Xtream.csproj

git add -A
git commit -m "v0.9.X - Description of changes"
git tag v0.9.X
git push origin master --tags
```

#### Step 3: Create GitHub Release

```bash
# Package as zip (required for Jellyfin auto-update)
zip -j /tmp/Jellyfin.Xtream-v0.9.X.zip Jellyfin.Xtream/bin/Release/net9.0/Jellyfin.Xtream.dll

gh release create v0.9.X /tmp/Jellyfin.Xtream-v0.9.X.zip \
  Jellyfin.Xtream/bin/Release/net9.0/Jellyfin.Xtream.dll \
  --title "v0.9.X" --notes "Description of changes" --latest
```

> **Important:** Pushing a git tag alone does NOT create a GitHub Release.
> You must run `gh release create` (or create it via the GitHub web UI) for
> the release to appear on the Releases page and be marked as "Latest".
> The zip file is required for Jellyfin's auto-update; the bare DLL is included for manual installs.

#### Step 4: Update repository.json on gh-pages

The plugin manifest at `https://uvagopisrinivas.github.io/Jellyfin.Xtream/repository.json` must be updated for Jellyfin's plugin catalog to see the new version. The `publish.yaml` workflow attempts this automatically, but often fails — always verify and update manually if needed.

```bash
# Get the MD5 checksum of the zip (used by Jellyfin auto-update)
md5 -q /tmp/Jellyfin.Xtream-v0.9.X.zip        # macOS
# md5sum /tmp/Jellyfin.Xtream-v0.9.X.zip | awk '{print $1}'  # Linux

# Stash any uncommitted work and switch to gh-pages
git stash
git checkout gh-pages
```

Edit `repository.json` and add a new entry at the **top** of the `versions` array (newest first):

```json
{
  "version": "0.9.X.0",
  "changelog": "Description of changes",
  "targetAbi": "10.11.0.0",
  "sourceUrl": "https://github.com/uvagopisrinivas/Jellyfin.Xtream/releases/download/v0.9.X/Jellyfin.Xtream-v0.9.X.zip",
  "checksum": "<md5 checksum of zip from above>",
  "timestamp": "2026-XX-XXTXX:XX:XXZ"
}
```

Then push and return to master:

```bash
git add repository.json
git commit -m "Update repository.json for v0.9.X"
git push origin gh-pages
git checkout master
git stash pop
```

Verify the manifest is live: `curl https://uvagopisrinivas.github.io/Jellyfin.Xtream/repository.json`

#### Step 5: Deploy to Docker Server

```bash
VERSION="0.9.X"
PLUGIN_DIR="/srv/nvme-appdata/configs/jellyfin/config/plugins/Jellyfin.Xtream_5d774c35-8567-46d3-a950-9bb8227a0c5d"

# Copy DLL to server
scp Jellyfin.Xtream/bin/Release/net9.0/Jellyfin.Xtream.dll yourserver:/tmp/

# On the server:
docker stop jellyfin
rm -rf "$PLUGIN_DIR"
mkdir -p "$PLUGIN_DIR"
cp /tmp/Jellyfin.Xtream.dll "$PLUGIN_DIR/"
cat > "$PLUGIN_DIR/meta.json" << EOF
{"Name": "Jellyfin Xtream","Guid": "5d774c35-8567-46d3-a950-9bb8227a0c5d","Version": "${VERSION}.0","TargetAbi": "10.11.0.0","Framework": "net9.0","Overview": "Stream content from an Xtream-compatible server.","Description": "Stream Live IPTV, Video On-Demand, and Series from an Xtream-compatible server using this plugin.","Category": "LiveTV","Owner": "uvagopisrinivas"}
EOF
chown -R 1000:100 "$PLUGIN_DIR"
docker start jellyfin

# Verify
sleep 20
docker logs jellyfin --tail 50 | grep "Jellyfin Xtream"
```

#### Step 6: Verify

1. Open Jellyfin Dashboard → Plugins → confirm correct version
2. Check Jellyfin plugin catalog shows the new version (may take a few minutes for GitHub Pages cache)
3. Check logs: `docker logs jellyfin --tail 200 | grep -i xtream`

## Known problems

### Loss of confidentiality

Jellyfin publishes the remote paths in the API and in the default user interface.
As the Xtream format for remote paths includes the username and password, anyone that can access the library will have access to your credentials.
Use this plugin with caution on shared servers.

## Troubleshooting

### Networking Configuration

Make sure you have correctly configured your [Jellyfin networking](https://jellyfin.org/docs/general/networking/):

1. Open your admin dashboard and navigate to `Networking`.
2. Correctly configure your `Published server URIs`.
   For example: `all=https://jellyfin.example.com`

### Plugin Not Loading

```bash
# Check if plugin file exists
ls -la /path/to/jellyfin/config/plugins/Jellyfin.Xtream_*/

# Check Jellyfin logs
docker logs your-jellyfin-container --tail 200 | grep -i "xtream\|plugin"

# Verify permissions (if needed)
chown -R jellyfin:jellyfin /path/to/jellyfin/config/plugins/
```

### Series Episodes Not Showing

1. Verify series is selected in plugin configuration (Dashboard → Plugins → Jellyfin Xtream → Series tab)
2. Check provider credentials are correct
3. Force library refresh: Dashboard → Libraries → Scan Library
4. Check logs for errors: `docker logs your-jellyfin-container -f`

### JSON Deserialization Errors

If you see errors like:
```
Cannot deserialize the current JSON object into type 'System.Collections.Generic.List'
```

This fork includes fixes for non-standard Xtream providers. Make sure you're using the latest version (v0.8.3+).

### VOD Duration Issues

If VOD movies are marked as complete after a few seconds:
- Ensure you're using v0.8.2 or later
- Check that the provider returns duration information in the API
- Verify `RunTimeTicks` is set in logs

### Rollback to Previous Version

```bash
VERSION="0.9.14"
PLUGIN_DIR="/srv/nvme-appdata/configs/jellyfin/config/plugins/Jellyfin.Xtream_5d774c35-8567-46d3-a950-9bb8227a0c5d"

cd /tmp
rm -f Jellyfin.Xtream.dll
wget "https://github.com/uvagopisrinivas/Jellyfin.Xtream/releases/download/v${VERSION}/Jellyfin.Xtream.dll"
docker stop jellyfin
rm -rf "$PLUGIN_DIR"
mkdir -p "$PLUGIN_DIR"
cp /tmp/Jellyfin.Xtream.dll "$PLUGIN_DIR/"
cat > "$PLUGIN_DIR/meta.json" << EOF
{"Name": "Jellyfin Xtream","Guid": "5d774c35-8567-46d3-a950-9bb8227a0c5d","Version": "${VERSION}.0","TargetAbi": "10.11.0.0","Framework": "net9.0","Overview": "Stream content from an Xtream-compatible server.","Description": "Stream Live IPTV, Video On-Demand, and Series from an Xtream-compatible server using this plugin.","Category": "LiveTV","Owner": "uvagopisrinivas"}
EOF
chown -R 1000:100 "$PLUGIN_DIR"
docker start jellyfin
```

## Version History

- **v0.9.53** - Reverted free channel direct play from v0.9.51/v0.9.52 (caused live stream issues).
- **v0.9.52** - Reverted VOD/episode bitrate reporting from v0.9.51 (caused playback errors); free-channel direct play is kept.
- **v0.9.51** - VOD and series episodes report the provider bitrate, so Jellyfin only transcodes when a stream is above the user limit. New Live TV option (on by default): play free channels directly on the device for faster switching.
- **v0.9.50** - VOD durations: opening a category keeps durations Jellyfin already has (they were wiped on every listing) and fetches missing ones from `get_vod_info` (4 at a time, newest first, at most 50 per listing). New scheduled task "Xtream: fill missing VOD metadata" (daily 03:00) queues a metadata refresh for Xtream movies missing a rating or duration, two per second.
- **v0.9.49** - New users get their Live TV tags (Free by default: `xtream-regular` and `xtream-restricted` blocked) immediately when they are created, instead of about 30 seconds later, so Parental Control shows them right away. A second run 30 seconds later remains as a safety net. Channel access table scrolls after 5 users; shorter page text. Copyright line for Uva Gopi Srinivas Kondisetty added to all source files; README names him as author and maintainer. Two-way sync: changing a user's tags in Users > Parental Control now updates their Channel access setting straight away (no tags = All, `xtream-restricted` = Regular & free, + `xtream-regular` = Free, + `xtream-free` = Regular); other combinations leave the setting unchanged and are restored at the next apply.
- **v0.9.48** - Channel access dropdown: All (provider, free and adult channels), Regular & free, Free, Regular. Default for every user, administrators included, is Free. Only All allows adult channels: the plugin now keeps the adult restriction tag (`xtream-restricted`) on every user not set to All, and removes it from users set to All (removing the tag by hand no longer sticks; use the dropdown). "All" is stored as Regular & free plus an adult flag, so older plugin versions can still read the settings. The Channel access table and dropdowns are styled inside the page, so an old cached stylesheet no longer leaves browser-default controls.
- **v0.9.47** - Reverted the v0.9.46 episode image changes: episodes again use their own still, else the series cover, as Primary only, and the Thumb/Backdrop image provider is removed (Thumb and Backdrop images already saved by v0.9.46 stay until deleted or replaced by a refresh). TV overrides: sort headers now match the page style and show a sort icon on load. Live TV page lists the plugin's tags with copy buttons, for adding them in Parental Control.
- **v0.9.46** - Administrators now follow the same Live TV access rule as everyone else (Free only unless added to the Channel access table). The adult restriction tag (`xtream-restricted`) is added once to every user, including new users (30 s after creation); remove it in Users > Parental Control to allow adult channels, and it is not added back. TV overrides page: click Number or Name to sort (uses the override value when set). Xtream series folders and episodes now also get a Thumb and a Backdrop when Jellyfin refreshes them: the episode still when there is one, otherwise the series backdrop, otherwise the series cover (one `get_series_info` call per series per hour). Episodes with an empty `movie_image` now fall back to the series cover for Primary.
- **v0.9.45** - Guide (EPG) for free channels, filled by the normal Refresh Guide task. English channels use the epg.kanya.io US guide (matched by playlist tvg-id; about 450 channels, e.g. CNN, Fox News, ABC/NBC News, History, BBC News, Bloomberg, Animal Planet). Telugu and Tamil channels use the epgshare01 India guide (matched by name; e.g. TV9 Telugu, NTV, Sakshi, Sun Gemini, HMTV, Raj TV, Polimer, News18 Tamil Nadu, Star Sports Khel). Star Maa, ETV and Colors Tamil are not in any free guide. Each guide is downloaded once per refresh and kept for an hour.
- **v0.9.44** - New free category `FREE | TAMIL` (iptv-org Tamil playlist; 85 of 110 channels working when checked). `FREE | ENGLISH` now also lists CNN, ABC News, CBS News, NBC News, Fox News, Fox Business, Fox Weather, Fox WNYW/KTTV and History channels, plus BBC News, Sky News, Bloomberg, CNBC, Al Jazeera English, DW, France 24, Euronews, Newsmax, Court TV, Law & Crime, Comedy Central, E!, Bravo, MTV, Paramount Network, SYFY, Hallmark, Top Gear, ESPN, ESPN 2, CBS Sports HQ, Food Network, BBC Earth/Food/Drama, PBS Nature, Smithsonian, Outdoor Channel and Nickelodeon (US feeds). Free channel keywords now also match names with brackets or punctuation. Fix free channels failing in the browser (`bufferAddCodecError`) after v0.9.43: Jellyfin reused a cached probe of the old lower quality; free channels now use a new media source id so each one is probed again once. Tick the new channels in Channel selection to show them.
- **v0.9.43** - Faster free channel start: many free playlists list several qualities (e.g. 360p to 1080p) and FFmpeg opened all of them before playing (ETV Comedy: ~35 s to start, probe 13.8 s vs 3.4 s for one quality). When a free channel opens, the plugin now reads its playlist and hands Jellyfin only the best quality up to 1080p. Playlists with one quality, separate audio tracks, or that fail to load are used as before.
- **v0.9.42** - Fix saving plugin settings failing with HTTP 500 (page kept spinning) after updating the plugin from the catalog. Jellyfin 12 restarts in the same process, so the previous plugin version stays loaded; the plugin looked up its "apply Live TV user access" task by name and found the old copy. It now queues the task by its own type and never fails the save because of it. Config pages now stop the spinner and show "Saving failed" when the server returns an error.
- **v0.9.41** - Fix the Channel access table on the Live TV page: users already added were not shown (the row's dropdown failed to build) and Add then reported "already added". The table now uses a plain dropdown, shows saved users, and gives clear messages (no user with that name, already in the list, type a name first). Also fix a typo on the VOD page that read the TMDB override checkbox through a browser global instead of its variable.
- **v0.9.40** - Live TV channel access per user: administrators get both and all other users get [FREE] channels only by default. Users added in the Channel access table at the top of the Live TV page (with a search box) get Regular only (provider channels) or Both. Provider channels are tagged `xtream-regular` and free channels `xtream-free`; the plugin adds the matching tag to each user's blocked tags on save, at startup and hourly (task "Xtream: apply Live TV user access"). Other blocked tags, including `xtream-restricted` for adult channels, are left unchanged. The free channel editor is removed; the four default free categories are fixed. Fix config pages losing category selections after the page was revisited: rows were added again and each visit added another Save handler with its own stale selection, so several saves raced.
- **v0.9.39** - Free channels: several categories, each with its own playlists, groups and keywords. Defaults use only English, Hindi, Telugu and Tamil iptv-org playlists: `FREE | CRICKET`, `FREE | TELUGU`, `FREE | KIDS` and `FREE | ENGLISH` (FX, AMC, MGM, Star Movies, AXN, Animal Planet, Nat Geo, Discovery). Categories can be added, edited and removed on the Live TV page. Free channel names end in `[FREE]` (also when renamed on the TV overrides page). Channels ticked in v0.9.38 stay ticked.
- **v0.9.38** - Free channels: add M3U playlists (default: iptv-org sports and India) on the Live TV page and the matching channels (default keywords: cricket channels) appear as an extra category, `FREE | CRICKET`, in the normal channel selection. They stream directly from their own URL (HLS supported, playlist user-agent/referrer passed to FFmpeg) and never use the Xtream provider or its connection limit. They transcode like provider channels, and can be renamed, renumbered and given a logo on the TV overrides page. No guide data for these channels.
- **v0.9.37** - Live TV auto-reconnect: some providers (behind Cloudflare) close live connections after 2 s to ~2 min with a normal HTTP 200 end-of-stream, which left playback frozen. The restream now reconnects immediately into the same buffer, so viewers only see a sub-second gap. Splices are packet-aligned (whole 188-byte MPEG-TS packets only), error responses (403/429/503) are never written into the stream, the old connection is always closed before a new one is opened (one provider connection at a time), reconnecting stops when nobody is watching, and it gives up after 8 consecutive connections that deliver no video. Roll back to v0.9.36 if live TV misbehaves.
- **v0.9.36** - Fix VOD metadata failing for providers that send `releasedate` as `dd-MM-yyyy` (e.g. `28-04-2023`): the date parse threw, so the whole `get_vod_info` response was discarded and no rating, genres, director, duration or codec info was applied. VOD release date, episode release date and season air date now accept common formats and fall back to empty instead of failing.
- **v0.9.35** - Restore VOD rating, genres and director on Jellyfin 12.x: 12.4 skips TMDB for channel videos (they always carry an `ExtraType`), so the VOD provider now fills `CommunityRating`, genres and director from Xtream `get_vod_info`. Also make the channel cache key stable: it used the config object's identity hash, which changed on every restart and config save, so Jellyfin rebuilt every folder from scratch after each restart.
- **v0.9.34** - Restricted Live TV categories: channels in the categories listed on the Live TV config page (default `FOR Adults`) get the tag `xtream-restricted`. Block that tag per user in Users → Parental Control to hide those channels. All other categories stay unrestricted.
- **v0.9.33** - Fix VOD playback still failing on Jellyfin 12.x for items imported by older plugin versions: VOD and Series episode channel items now report a fixed `DateModified`, which makes Jellyfin force-update existing items and rewrite their stale saved media sources (old GUID `Id`).
- **v0.9.32** - Fix VOD/Series playback on Jellyfin 12.x (400 "Error processing request"): channel media sources no longer set a GUID `Id`, which newer Jellyfin filters out when it matches no library item. Live TV keeps its generated `Id`. Bumping the version also forces a channel refresh so previously saved sources are rewritten.
- **v0.9.31** - Fix VOD HEVC/MKV CPU-transcode stutter: when the Xtream provider returns no codec info (empty video/audio arrays), the plugin no longer advertises an empty MediaStreams source as direct-play. Jellyfin now probes the stream and builds a proper hardware (NVDEC/NVENC) transcode instead of a flag-less CPU software transcode. Files with known codecs (H.264/AAC MP4) still remux as before.
- **v0.9.30** - Revert live TV restream to original behavior (no auto-reconnect/backoff/stall handling); keeps the VOD play-time metadata fix. The reconnect experiments were removed as the underlying live TV issues were traced to the provider's connection limit rather than the plugin.
- **v0.9.29** - Live TV auto-reconnect: restream now automatically reconnects when the provider closes the source connection (common for IPTV feeds that drop long-lived HTTP connections), fixing live channels stopping every 60-90 seconds.
- **v0.9.28** - VOD play-time metadata fetch: fetch codec/duration info via get_vod_info when user clicks play, eliminating the slow 1GB probe and fixing laggy seeking/playback errors.
- **v0.9.24** - Debug season/episode images: add logging for cover URLs, fallback episode image to series cover when MovieImage is empty.
- **v0.9.23** - Add images to series seasons and episodes: wire up season cover and episode MovieImage to channel items.
- **v0.9.22** - Fix VOD image crash: rewrite dead Xtream provider image URLs (starshare.live, webhop.live) to use configured BaseUrl. Prevents "Unable to convert any images to local" crashes on large categories.
- **v0.9.21** - Fix HLS fatal error on VOD: always enable probing for non-live streams so Jellyfin discovers codecs and builds proper transcode commands.
- **v0.9.20** - Fix series playback: use Container FolderType for series items so Jellyfin resolves inline media sources correctly.
- **v0.9.19** - Fix series playback error "Unable to find a valid media source": pass durationSecs and name to episode media source, skip episodes with invalid IDs.
- **v0.9.17** - Show global channel number next to channel names in Live TV config page. Fixes category-filtered API returning sequential numbers instead of real provider numbers.
- **v0.9.16** - Fix VOD duration not showing and premature watched status: keep probing enabled when duration is unknown so Jellyfin can discover stream length for movies with language tags in title.
- **v0.9.15** - Fix SemaphoreFullException in XtreamVodProvider: semaphore was being recreated mid-use due to CurrentCount check; now tracks configured max separately and captures semaphore reference locally.
- **v0.9.14** - Tri-state category selection (full/none/partial) fix; language filter restricted to VOD and Series pages only.
- **v0.9.13** - Remove per-restart cache invalidation (_instanceId) to prevent slow series loading and SQLite constraint errors on restart. Keep 12-hour time-based rotation only.
- **v0.9.11** - Optimize series image fallback: resolve series cover once and reuse for all seasons/episodes instead of per-item lookups.
- **v0.9.10** - Performance: defer per-item VOD info fetching to metadata refresh, reducing folder load from ~90s to under 3s for large categories.
- **v0.9.6** - Parse audio languages from stream titles to populate multi-track audio in player UI. Restored IDisableMediaSourceDisplay to prevent probe errors.
- **v0.9.5** - Enable audio track discovery for VOD/Series: removed IDisableMediaSourceDisplay so Jellyfin probes remote streams and discovers all audio languages. Added diagnostic logging for Xtream API audio info.
- **v0.9.4** - Audio language track discovery: leave MediaStreams empty for VOD/Series so Jellyfin probes all audio tracks.
- **v0.9.3** - Add per-item error handling across all channels to prevent plugin crashes from malformed API data
- **v0.9.2** - Add TMDB provider ID to VOD channel items for better subtitle provider support
- **v0.9.1** - Fix null/empty string handling for images, subtitles, and metadata across all channels
- **v0.9.0** - Allow SDK roll forward to latest major version
- **v0.8.9** - Add ImageUrl and SeriesName to episodes and seasons for TV app compatibility
- **v0.8.6** - Fixed empty seasons on TV apps (lazy evaluation issue)
- **v0.8.5** - Fixed Season model mapping and series episode access
- **v0.8.4** - Fixed series seasons filtering (regression fix)
- **v0.8.3** - Fixed JSON deserialization for non-standard providers
- **v0.8.2** - Series episodes and VOD duration fixes
- **v0.8.1** - User agent updates and account expiry fixes

## Technical Details

### Issues Fixed

#### Empty Seasons on TV Apps (v0.8.6)
**Problem:** Series episodes showed correctly on browser and phone apps, but TV apps (Android TV, etc.) showed empty seasons.

**Root Cause:** Lazy evaluation of IEnumerable - TV apps may not properly enumerate deferred execution results.

**Solution:** Added `.ToList()` calls to force immediate evaluation in `GetSeasons()` and `GetEpisodes()`.

#### Series Episodes Disappearing
**Problem:** Episodes disappeared when the last episode of a season was watched.

**Root Cause:** The `GetSeasons()` method used `series.Episodes.Keys` to determine seasons. When the Xtream API filtered watched episodes, the Episodes dictionary lost keys, causing seasons to disappear.

**Solution:** Changed to use `series.Seasons` list as primary source, with Episodes.Keys as fallback. Fixed Season model JSON mapping (`SeasonId` → `Id`, `Cast` → `SeasonNumber`).

#### VOD Duration Tracking
**Problem:** VOD movies marked as complete after only a few seconds of playback.

**Root Cause:** `RunTimeTicks` was not set on `ChannelItemInfo` and `MediaSourceInfo`, causing Jellyfin to treat videos as 0 seconds long.

**Solution:** 
- Added `durationSecs` parameter to `GetMediaSourceInfo()`
- Modified `VodChannel` to fetch detailed VOD info including duration
- Set `RunTimeTicks` on both `ChannelItemInfo` and `MediaSourceInfo`

#### JSON Deserialization
**Problem:** Some Xtream providers return objects instead of arrays, causing deserialization errors.

**Solution:** Added `ObjectOrArrayConverter` to handle both formats gracefully.

#### Crash Prevention
**Problem:** Direct dictionary access could throw `KeyNotFoundException`.

**Solution:** Added `TryGetValue()` checks before accessing Episodes dictionary.

### Code Changes Summary

**StreamService.cs:**
- `GetSeasons()`: Uses Seasons list with SeasonNumber, falls back to Episodes.Keys
- `GetEpisodes()`: Added TryGetValue check for safe dictionary access
- `GetMediaSourceInfo()`: Added durationSecs parameter and RunTimeTicks setting

**VodChannel.cs:**
- Deferred VOD info fetching to XtreamVodProvider metadata refresh for fast browsing
- Builds channel items from stream list data only (single API call per category)

**SeriesChannel.cs:**
- Passes episode duration to GetMediaSourceInfo()
- Updated Season lookup to use SeasonNumber
- Optimized image fallback: series cover resolved once via ResolveSeriesFallbackImage() and passed to all seasons/episodes

**Season.cs:**
- Fixed JSON property mappings (id → Id, season_number → SeasonNumber)

**XtreamClient.cs:**
- Added ObjectOrArrayConverter for flexible JSON parsing

## Support & Contributing

- **Issues**: [GitHub Issues](https://github.com/uvagopisrinivas/Jellyfin.Xtream/issues)
- **Maintainer**: [uvagopisrinivas](https://github.com/uvagopisrinivas)
- **Based on**: [Kevinjil/Jellyfin.Xtream](https://github.com/Kevinjil/Jellyfin.Xtream) by Kevin Jilissen
- **Pull Requests**: Contributions welcome!

## License

Copyright (C) 2026 Uva Gopi Srinivas Kondisetty. Based on work copyright (C) 2022 Kevin Jilissen.

This project is licensed under the GNU General Public License v3.0 - see the [LICENSE](LICENSE) file for details.
