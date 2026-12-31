<p align="center">
  <img src="docs/assets/logo.svg" width="120" alt="Jellyfin Extended logo">
</p>

# Jellyfin Extended

A Jellyfin 12 plugin that adds new features.

![The Jellyfin Extended admin page, listing devices with an Auto, HDR on or HDR off setting for each](docs/assets/admin-page.jpg)

## Features

- Choose Auto, HDR on or HDR off for each device, so a device with wrong HDR contrast can use Jellyfin's transcoding and tone mapping instead.
- On Auto, the default, get HDR films transcoded in a browser on an SDR screen. Native apps stay unchanged on Auto, so set those by hand.
- Set any device from the admin page, under Dashboard > Plugins > Jellyfin Extended.
- Set your own browser from its playback settings page, which also says what Auto currently detects (v1.2 and later).
- Sign in with one click to profiles without a password, in clients that show the web login page (v1.3 and later). Off by default.
- Hide Forgot Password on the web login page while it shows the profiles (v1.3.1 and later). It still shows on the form with the name and password. Off by default.
- Hide the view's name or the number of items above a library (v1.4 and later). The view's name is also the button that opens Genres, Suggestions and the other views. Both are off by default.
- Hide Play All and Shuffle above a library, and on cards the play button, the watched and favourite buttons, the menu button, or every button on people's cards or on phones (v1.4 and later). Each has its own setting, off by default.
- On an item's page, hide the poster if the item has artwork or a logo, and the title where the logo already shows it (v1.4 and later). Each has its own setting, off by default.
- Colour ratings from red to green by how high they are (v1.4 and later). Off by default.
- On an item's page and in the player, shorten the audio names to the language's code such as EN, and show the channels and the default one in the open list (v1.4 and later). Off by default.
- On an item's page and in the player, shorten the subtitle names to the language's code, with a note for forced and SDH (v1.4 and later). Off by default.
- On an item's page, show the video and audio quality as badges such as 4K, DoVi and 5.1, and give the versions short names such as Extended (v1.4 and later). Off by default.
- Open menus, such as the one behind the three dots, right under their button, or right above it where there is no room, as in the player (v1.4 and later). Off by default.
- On an item's page, collapse the credits and tags behind a Show more button (v1.4 and later). Off by default.
- Tell browsers the encoding of Jellyfin's stylesheets, which could otherwise show icons as odd characters (v1.4 and later). Always on.
- Pick a theme for the web client (v1.4 and later). It only changes Jellyfin's Dark theme, so users who picked another keep theirs, and the admin pages keep Jellyfin's look. Off by default.

## Usage

Requires Jellyfin 12.x, with tone mapping turned on under Dashboard > Playback > Transcoding.

1. Under Dashboard > Plugins > Repositories, add this repository URL:
   `https://brydlstepan.github.io/jellyfin-extended/manifest.json`
2. Under Dashboard > Plugins > Catalog, install Jellyfin Extended.
3. Restart Jellyfin. The plugin shows as Active under Dashboard > Plugins.

Jellyfin then downloads new versions by itself, at startup and once a day, and uses them after its next restart. Versions 1.3 and older need one last update by hand, from the catalog.

For example, if a phone shows HDR films with too much contrast, find it on the admin page and set it to HDR off. Its next playback of an HDR film is transcoded to SDR.

To turn on one-click sign-in, tick **Sign in with one click for profiles without a password** in the admin page's **User interface** tab. Anyone who can open the login page can then see which visible profiles have no password, and sign in to them. Administrators without a password still get the password form, and so do users of another sign-in provider, such as LDAP.

To pick a theme, use the **Themes** card in the **User interface** tab. It applies to everyone from their next page load. Custom CSS from Dashboard > Branding is applied after the theme, so use it for your own changes.

## Development

This needs the .NET 10 SDK, and Node for the page scripts' tests. Run the tests, then build the plugin:

```bash
dotnet test tests/Jellyfin.Plugin.Extended.Tests
node --test tests/scripts/names.test.js
dotnet build src/Jellyfin.Plugin.Extended -c Release -o artifacts/plugin
```

After building, check it against a throwaway Jellyfin 12 server with generated clips. This needs Docker and PowerShell 7:

```bash
pwsh tests/real-server/run.ps1
```

To check installing through a plugin repository, on another throwaway server:

```bash
pwsh tests/real-server/repository.ps1
```

To install a local build by hand:

1. Stop Jellyfin.
2. Copy `Jellyfin.Plugin.Extended.dll` and `meta.json` from `artifacts/plugin` to `<config>/plugins/JellyfinExtended_<version>/`.
3. Start Jellyfin. The plugin shows as Active under Dashboard > Plugins.

To release, set the new version in `meta.json` and the csproj, such as `1.2.0.0`, merge that to `main`, then push the matching short tag, such as `v1.2`. The Release workflow runs the tests, creates the GitHub release with the plugin zip, and adds the version to `manifest.json` on the `manifest` branch, which GitHub Pages serves.

To contribute, open an issue first. Support is best-effort, so a reply may take a while.

## Docs

- [Architecture](docs/ARCHITECTURE.md)
