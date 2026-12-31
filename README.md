<p align="center">
  <img src="docs/assets/logo.svg" width="120" alt="Jellyfin Extended logo">
</p>

# Jellyfin Extended

A Jellyfin 12 plugin that adds new features.

![The web client's home page in the Cinematic dark theme, with rows of film posters](docs/assets/theme-home.jpg)

The films in these screenshots are invented, and so is their artwork. The plugin comes with no films or artwork.

## Features

The settings are under Dashboard > Plugins > Jellyfin Extended, in two tabs. HDR is on Auto for every device, and everything in the **User interface** tab is off until you turn it on.

### Playback tab

![The Playback tab, listing devices with an Auto, HDR on or HDR off setting for each](docs/assets/admin-playback.jpg)

**HDR by device** helps when a device shows HDR films with wrong contrast. Choose for each device:

| Setting | What happens |
|---|---|
| Auto | A browser on an SDR screen gets HDR films transcoded to SDR. Native apps stay unchanged, so set those by hand. |
| HDR on | The device gets films as Jellyfin would send them without the plugin. |
| HDR off | HDR films are transcoded to SDR with Jellyfin's tone mapping. |

You can also set your own browser from its playback settings page, which says what Auto currently detects.

### User interface tab

![The User interface tab, with the theme on Cinematic dark and settings for libraries and cards](docs/assets/admin-interface.jpg)

| Card | What you can do |
|---|---|
| Themes | Pick **Cinematic dark**: near-black, with large artwork and few borders, on computers and phones. |
| Libraries | Hide the button with the view's name (it also opens Genres, Suggestions and the other views), the number of items, or Play All and Shuffle. |
| Cards | Hide the play button, the watched and favourite buttons, or the menu button. Hide every button on people's cards, or on all cards on phones. |
| Item pages | Hide the poster, or the title when the logo shows it.<br>Colour ratings from red to green by score.<br>Shorten audio and subtitle names to the language's code, such as EN, in the player too.<br>Show the quality as badges, such as 4K, DoVi and 5.1, and give versions short names, such as Extended.<br>Collapse the credits and tags behind a Show more button. |
| Menus | Open menus right under their button instead of over it. |
| Login page | Sign in with one click to profiles without a password, and hide Forgot Password while choosing a profile. |

A film's page with the theme and most of the **Item pages** settings on:

![A film's page in the Cinematic dark theme, with its logo over the artwork, coloured ratings, quality badges and short track names](docs/assets/theme-film.jpg)

### Always on

- Browsers are told the encoding of Jellyfin's stylesheets, which could otherwise show icons as odd characters.

## Usage

Requires Jellyfin 12.x, with tone mapping turned on under Dashboard > Playback > Transcoding.

1. Under Dashboard > Plugins > Repositories, add this repository URL:
   `https://brydlstepan.github.io/jellyfin-extended/manifest.json`
2. Under Dashboard > Plugins > Catalog, install Jellyfin Extended.
3. Restart Jellyfin. The plugin shows as Active under Dashboard > Plugins.

Jellyfin then downloads new versions by itself, at startup and once a day, and uses them after its next restart. Versions 1.3 and older need one last update by hand, from the catalog.

For example, if a phone shows HDR films with too much contrast, find it in the admin page's **Playback** tab and set it to HDR off. Its next playback of an HDR film is transcoded to SDR.

To turn on one-click sign-in, tick **Sign in with one click for profiles without a password** in the admin page's **User interface** tab. Anyone who can open the login page can then see which visible profiles have no password, and sign in to them. Administrators without a password still get the password form, and so do users of another sign-in provider, such as LDAP.

To pick a theme, use the **Themes** card in the **User interface** tab. It applies to everyone from their next page load. It only changes Jellyfin's Dark theme, so users who picked another keep theirs, and the admin pages keep Jellyfin's look. Custom CSS from Dashboard > Branding is applied after the theme, so use it for your own changes.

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
