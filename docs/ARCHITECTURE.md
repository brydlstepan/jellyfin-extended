# Architecture

The plugin changes what a device tells Jellyfin it can play. When a device should get SDR, the plugin limits the video range in its playback request, and Jellyfin's own transcoding and tone mapping do the rest. It can also tell the login page which profiles have no password, so one click signs in to them, and gives the web client a theme.

## Overview

```mermaid
flowchart LR
  browser[Web client] -->|injected script adds screen report| playback[PlaybackInfo middleware]
  app[Native app] --> playback
  playback -->|limited to SDR if needed| jellyfin[Jellyfin transcoding]
  playback --> config[(Plugin configuration)]
  browser -->|own device| own[Device API]
  admin[Admin page] -->|any device| adminApi[Admin API]
  own --> config
  adminApi --> config
  admin -->|server settings| settingsApi[Settings API]
  settingsApi --> config
  login[Login page] --> publicUsers[One-click sign-in middleware]
  publicUsers --> config
  login --> pageMiddleware[Web client page middleware]
  pageMiddleware --> config
  publicUsers -->|marks profiles without a password| users[Jellyfin's public user list]
```

## Components

| Component | Responsibility | Lives in |
|---|---|---|
| Plugin and configuration | Stores each device's mode, by device ID. Auto is the default and isn't stored. Also stores the server settings | `src/Jellyfin.Plugin.Extended/Plugin.cs`, `PluginConfiguration.cs` |
| PlaybackInfo middleware | Rewrites the playback request of a device that should get SDR | `src/Jellyfin.Plugin.Extended/PlaybackInfoMiddleware.cs` |
| SDR profile | Limits the device profile's video range to SDR. It doesn't touch audio | `src/Jellyfin.Plugin.Extended/SdrProfile.cs` |
| Screen report | Decides whether a mode and a screen report mean SDR. Off always does, and Auto does only for an `sdr` report | `src/Jellyfin.Plugin.Extended/ScreenReport.cs` |
| Web client page middleware | Adds the script and the selected theme to the web client's page, and a style for each part a setting hides: Forgot Password beside the profiles, a library's view button, its item count, and its Play All and Shuffle, the buttons on cards, and an item page's poster and title. Adds the rating colours, the short audio and subtitle names, the quality badges, the collapsed details and the menu position when they are on. Says that the web client's stylesheets are UTF-8, so that browsers read their icons right, and compresses the page | `src/Jellyfin.Plugin.Extended/WebClientPageMiddleware.cs` |
| Themes | One stylesheet per theme, embedded in the plugin | `src/Jellyfin.Plugin.Extended/Themes/` |
| Web client script | Sends the `X-Extended-Screen` header and adds the toggle to the playback settings page | `src/Jellyfin.Plugin.Extended/screen-report.js` |
| Rating colours script | Marks each rating with a colour by how high it is | `src/Jellyfin.Plugin.Extended/rating-colors.js` |
| Track names script | Shortens the audio and subtitle names on an item's page and in the player to the language's code | `src/Jellyfin.Plugin.Extended/track-names.js` |
| Quality badges script | Shows an item's video and audio channels as badges and shortens the version names | `src/Jellyfin.Plugin.Extended/quality-badges.js` |
| Collapse details script | Hides an item's credits and tags behind a Show more button | `src/Jellyfin.Plugin.Extended/collapse-details.js` |
| Detail poster script | Marks an item's poster until it's known whether artwork comes, for the setting that hides the poster | `src/Jellyfin.Plugin.Extended/detail-poster.js` |
| Menu position script | Opens a menu under or above its button instead of over it | `src/Jellyfin.Plugin.Extended/menu-position.js` |
| Device API | Reads and sets the calling device's mode, using the device its token was issued to | `src/Jellyfin.Plugin.Extended/HdrOverrideController.cs` |
| Admin API and page | Lists every device and sets any device's mode, for admins only | `src/Jellyfin.Plugin.Extended/AdminDevicesController.cs`, `Web/devices.html` |
| One-click sign-in middleware | When the setting is on, sets `HasPassword` to `false` in `GET /Users/Public` for enabled non-administrators with no password and Jellyfin's default sign-in provider | `src/Jellyfin.Plugin.Extended/OneClickSignInMiddleware.cs` |
| Response editor | Holds back one of the server's responses so a middleware can change its body. Both login page features use it | `src/Jellyfin.Plugin.Extended/ResponseEditor.cs` |
| Settings API | Reads and sets the server settings, for admins only | `src/Jellyfin.Plugin.Extended/SettingsController.cs` |
| Release | Tests, packages and publishes a version when a `v*` tag is pushed | `.github/workflows/release.yml`, `.github/scripts/release.ps1` |

## Data flow

1. The web client's page loads with the script in it. The script reports the screen as `sdr`, `hdr` or `unknown` on each playback request. Native apps send no report.
2. A device asks Jellyfin for playback info.
3. The middleware looks up the device's mode. If the mode and report mean SDR, it limits the request's video range to SDR.
4. Jellyfin sees that the HDR video isn't supported, so it transcodes and tone maps it. Anything unexpected in a request passes through unchanged.

For one-click sign-in, the login page asks for the public users before anyone signs in. The middleware changes only the `HasPassword` value of matching profiles, and only in the response. The web client then signs in to a marked profile with an empty password, which Jellyfin checks as usual.

## Key decisions

- **One plugin:** later features join this plugin, each as its own card on the admin page, in the Playback or User interface tab.
- **Auto in native apps:** it leaves them unchanged, because they don't report their screen. Set those devices by hand.
- **Settings follow the device:** they're saved on the server by device ID, so they survive a logout. New browser data means a new device ID, which starts on Auto.
- **One-click sign-in is off by default:** it tells anyone who can open the login page which visible profiles have no password. Jellyfin 12 stopped saying so. Administrators are never marked.
- **Themes are CSS only:** anything that needs a script or a server change is its own setting on the admin page, not part of a theme. A new theme is a stylesheet, a `Theme` value, a line in the csproj and an option on the admin page.
- **The theme sits at the start of the page's body:** the web client keeps adding styles to the head, and the theme has to come after them. The server's custom CSS lands further down, so it wins over theme rules of the same specificity. That's also why a theme can't use `@scope`, which beats unscoped rules whatever the order.
- **Releases:** a version tag runs GitHub Actions. The `manifest` branch holds the plugin repository's manifest, which GitHub Pages serves.
- **Tests:** unit tests run in CI, and the real-server test is a local script because it needs Docker and a Jellyfin server.

## Constraints

- Jellyfin 12.x only.
- Tone mapping must be turned on in the server's transcoding settings.
- The plugin doesn't change media files or fix a browser's own HDR-to-SDR conversion.
- No film clips in the repo. Test clips are generated.
