# cairo-extensions

Extensions for [Cairo Desktop](https://github.com/cairoshell/cairoshell).

Cairo loads any DLL in `%LOCALAPPDATA%\Cairo Desktop\Extensions\` (or `<install dir>\Extensions\`) that MEF-exports an `IDependencyRegistrant`.

| Extension | What it does |
|---|---|
| [Theme Manager](src/CairoDesktop.ThemeManager) | Install, update and remove themes from a GitHub repo, Omarchy-style |
| [Extension Manager](src/CairoDesktop.ExtensionManager) | Install, update and remove extensions from GitHub releases or a .zip/.dll |
| [Weather](src/CairoDesktop.Weather) | Current conditions in the menu bar, with an hourly and 7-day forecast dropdown |
| [Wallpaper of the Day](src/CairoDesktop.WallpaperOfTheDay) | A new desktop picture every day from Bing, Wikimedia Commons or NASA APOD |

## Wallpaper of the Day

Sets a new wallpaper every day and adds a picture icon to the menu bar. Click it for today's picture with its title, story and credit, plus **Previous day** / **Next day**, **Refresh**, **About this picture**, **Save a copy...** and **Wallpaper settings...**.

- Sources, all free with **no API key or account**: Bing's homepage image (Ultra HD by default, your Windows region's market), Wikimedia Commons' Picture of the Day, NASA's Astronomy Picture of the Day (public `DEMO_KEY`; put your own in `NasaApiKey` in settings.json if you hit its limit).
- Sets it in both places a desktop picture comes from: Cairo's own desktop (Cairo's *Image* background, drawn when Cairo is your shell) and the Windows wallpaper (what you see when Cairo runs alongside Explorer). The Windows part can be turned off.
- Fit: Fill, Fit, Stretch, Center, Span. Checks hourly, and only touches the desktop when a new picture arrives, so a background you pick in Cairo settings lasts until the next one. Browse back up to 7 days (Bing) or 30 (others); it returns to today's picture the next day.
- Turning it off in settings puts back the background you had before.
- Cairo already has a *Bing image of the day* background, but it downloads once and never refreshes; this replaces it.
- Data: `%LOCALAPPDATA%\Cairo Desktop\WallpaperOfTheDay\` (`settings.json`, `Images\` keeps the last 14 pictures).
- Install with the Extension Manager: `josuave/cairo-extensions` (pick *CairoDesktop.WallpaperOfTheDay*), or copy `CairoDesktop.WallpaperOfTheDay.dll` to the Extensions folder and restart Cairo.
- Pictures belong to their owners (credit shown in the dropdown). Icon from [Lucide](https://lucide.dev) (ISC).

## Weather

Puts the current conditions in the menu bar (line icon + temperature). Click it for a forecast card: conditions, feels like, high/low, humidity, wind, rain chance, the next 12 hours, 7 days with temperature range bars, and sunrise/sunset. Everything is drawn with the current Cairo theme's brushes.

- Based on Cairo's [Weather sample](https://github.com/cairoshell/CairoExtensionSamples/tree/master/WeatherNet6), rebuilt on [Open-Meteo](https://open-meteo.com): **no API key or account**, and no Windows location permission. Pick your place in **Weather settings...** (search by city name).
- Units: Automatic (from your Windows region), °F/mph, or °C/km/h. Optional: show the condition text next to the temperature.
- Refreshes every 15 minutes. If the network drops it keeps the last forecast (dimmed) and retries sooner.
- Settings: `%LOCALAPPDATA%\Cairo Desktop\Weather\settings.json`. One shared fetch feeds every menu bar on multi-monitor setups.
- Install with the Extension Manager: `josuave/cairo-extensions` (pick *CairoDesktop.Weather*), or copy `CairoDesktop.Weather.dll` to the Extensions folder and restart Cairo.
- Icons from [Lucide](https://lucide.dev) (ISC). Weather data by Open-Meteo.com (CC BY 4.0).

## Theme Manager

Adds **Themes...** to the Cairo menu. Paste a GitHub repo, click Install, click a theme to preview it on the manager window (drawn with Cairo's theme brushes, with color swatches per theme), then Apply.

- Accepts `owner/repo`, `https://github.com/owner/repo`, or `https://github.com/owner/repo/tree/<branch>/<folder>` to install just one folder.
- Downloads the repo zip (no git needed) and copies every `.xaml` `ResourceDictionary` into `%LOCALAPPDATA%\Cairo Desktop\Themes\`. One repo can hold many themes.
- **Omarchy themes work too**: point it at any Omarchy theme repo (e.g. `vyrx-dev/omarchy-aamis-theme`, or `https://github.com/basecamp/omarchy/tree/master/themes` for all stock ones). Each folder with a `colors.toml` (or older `alacritty.toml`) becomes a Cairo theme named `Omarchy <Name>`, built from the palette with the same templates as the bundled Omarchy collection.
- Keeps `%LOCALAPPDATA%\Cairo Desktop\ThemeManager\repos.json` (repo, branch, commit, files), so it can:
  - **Update**: compare the branch head with the installed commit, re-download if changed, delete themes removed upstream, reload the current theme.
  - **Remove**: delete exactly the files that repo installed. Falls back to Default if the current theme goes.
- **Apply** sets Cairo's `Theme` setting (Cairo reloads live; some parts need **Restart Cairo**).
- **Private repos**: click *GitHub token...* and paste a fine-grained token with read-only *Contents* access. Stored encrypted with Windows DPAPI.
- Skips files whose name another repo already installed, reserved names (`Cairo`, `Default`), and backs up a hand-installed theme it overwrites (`.xaml.bak`).

**Security:** theme XAML can instantiate .NET types when Cairo loads it. The installer rejects obvious risks (`ObjectDataProvider`, `x:Code`, code namespaces other than `System`/Cairo/ManagedShell), but it is not a sandbox. Install only repos you trust.

## Extension Manager

Adds **Extensions...** to the Cairo menu. Same look as the Theme Manager.

- **Install** from `owner/repo` (its latest GitHub release) or a local `.zip`/`.dll` path (or *From file...*).
- Release assets are named `<Extension>-<tfm>.zip` (or `.dll`). It picks the build for the running Cairo:
  `net480` for .NET Framework builds, otherwise the newest `netN.0-windows` not newer than Cairo's runtime.
  A release with several extensions shows a picker. This repo's [Release workflow](.github/workflows/release.yml) publishes assets in that format when a `v*` tag is pushed.
- Lists managed, hand-added and built-in extensions, with **Check for updates**, **Update**, **Remove**.
- **Restart needed:** Cairo loads extensions at startup and keeps their DLLs locked. Updating or removing a loaded
  extension renames its DLL to `*.dll.replaced-<n>` (Cairo's `*.dll` scan skips it), writes the new one, and marks
  the row *restart to load/remove*. Leftovers are deleted the next time Cairo starts. **Restart Cairo** turns accent-colored when needed.
- Shares the GitHub token with the Theme Manager (`%LOCALAPPDATA%\Cairo Desktop\GitHub\token.bin`, DPAPI). Private repos need it.
- Manifest: `%LOCALAPPDATA%\Cairo Desktop\ExtensionManager\extensions.json`.

**Security:** extensions run inside Cairo with your full account access. Only install from people you trust.

### Compared to Omarchy

`omarchy-theme-install <url>` git-clones one theme per repo into `~/.config/omarchy/themes/<name>` and applies it; `update` runs `git pull` in each; `remove` deletes the folder. Cairo themes are single files in one flat folder, so this extension uses a manifest instead of one clone per theme.

### Install

1. Get the DLL matching your Cairo build from the latest [Build](../../actions/workflows/build.yml) run's artifacts:
   - `net6.0-windows`: default 64-bit installer
   - `net10.0-windows`: ARM64 installer
   - `net480`: the `_net480` installers
2. Copy `CairoDesktop.ThemeManager.dll` to `%LOCALAPPDATA%\Cairo Desktop\Extensions\`.
3. Restart Cairo. Uninstall by deleting the DLL.

### Tests

UI tests run Cairo in Windows Sandbox with [xltl](https://github.com/josuave/xltl). See [tests/ThemeManager.E2E](tests/ThemeManager.E2E).

### Build

```sh
git clone --recursive https://github.com/josuave/cairo-extensions
dotnet build src/CairoDesktop.ThemeManager -c Release
# on Linux/macOS add: -p:EnableWindowsTargeting=true
```

Builds against Cairo's own projects from the `external/cairoshell` submodule (upstream `cairoshell/cairoshell`) without copying them: only `CairoDesktop.ThemeManager.dll` is output. Needs the .NET 10 SDK.
