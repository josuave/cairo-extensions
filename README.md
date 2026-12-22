# cairo-extensions

Extensions for [Cairo Desktop](https://github.com/cairoshell/cairoshell).

Cairo loads any DLL in `%LOCALAPPDATA%\Cairo Desktop\Extensions\` (or `<install dir>\Extensions\`) that MEF-exports an `IDependencyRegistrant`.

| Extension | What it does |
|---|---|
| [Theme Manager](src/CairoDesktop.ThemeManager) | Install, update and remove themes from a GitHub repo, Omarchy-style |
| [Extension Manager](src/CairoDesktop.ExtensionManager) | Install, update and remove extensions from GitHub releases or a .zip/.dll |
| [Weather](src/CairoDesktop.Weather) | Current conditions in the menu bar, with an hourly and 7-day forecast dropdown |

Theme Manager and Extension Manager check GitHub for updates in the background (see [Update checks](#update-checks)).

## Theme Manager

Adds **Themes...** to the Cairo menu. Paste a GitHub repo, click Install, click a theme to preview it on the manager window (drawn with Cairo's theme brushes, with color swatches per theme), then Apply.

- Accepts `owner/repo`, `https://github.com/owner/repo`, or `https://github.com/owner/repo/tree/<branch>/<folder>` to install just one folder.
- Downloads the repo zip (no git needed) and copies every `.xaml` `ResourceDictionary` into `%LOCALAPPDATA%\Cairo Desktop\Themes\`. One repo can hold many themes.
- **Omarchy themes work too**: point it at any Omarchy theme repo (e.g. `vyrx-dev/omarchy-aamis-theme`, or `https://github.com/basecamp/omarchy/tree/master/themes` for all stock ones). Each folder with a `colors.toml` becomes a Cairo theme named `Omarchy <Name>`, built from the palette with the same templates as the bundled Omarchy collection.
  - Every `colors.toml` generation is understood (the original `color0`–`color15` set, the `bg`/`fg`/`purple` semantic keys, and today's `background`/`foreground`/`magenta`), resolved the same way Omarchy's `omarchy-theme-color` does, including `mode`/`theme_type`/`light.mode` for light themes and the theme's own `accent`.
  - Themes from before `colors.toml` work from `alacritty.toml`, `kitty.conf` or `ghostty.conf`, with the accent taken from `walker.css`, `hyprland.conf` or `mako.ini` the way those themes showed it.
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

## Weather

Puts the current conditions in the menu bar (line icon + temperature). Click it for a forecast card: conditions, feels like, high/low, humidity, wind, rain chance, the next 12 hours, 7 days with temperature range bars, and sunrise/sunset. Everything is drawn with the current Cairo theme's brushes.

- Based on Cairo's [Weather sample](https://github.com/cairoshell/CairoExtensionSamples/tree/master/WeatherNet6), rebuilt on [Open-Meteo](https://open-meteo.com): **no API key or account**, and no Windows location permission. Pick your place in **Weather settings...** (search by city name).
- Extra details in the card: UV index, US air quality index (AQI), pressure and visibility.
- **Saved places**: every place you pick is remembered (up to 8). Switch between them from the dropdown or the settings window.
- Units: Automatic (from your Windows region), °F/mph, or °C/km/h.
- Menu bar: temperature, conditions + temperature, feels like, or high/low. Or **Cycle** through the stats you pick (temperature, feels like, high/low, humidity, wind, rain chance, UV, air quality) every 3–20 seconds, with a choice of transition (Drift, Fade, Slide, Roll, Flip, Blur or None; picking one plays it once on the bar). It holds still while you hover or the dropdown is open. **Steady width** (on by default) reserves room for the widest stat so the item never shifts; the text can sit next to the icon, left, center or right in that space. The icon can sit left or right of the text, or be hidden.
- Refreshes every 5, 10, 15 (default), 30 or 60 minutes. If the network drops it keeps the last forecast (dimmed) and retries sooner.
- Settings: `%LOCALAPPDATA%\Cairo Desktop\Weather\settings.json`. One shared fetch feeds every menu bar on multi-monitor setups.
- Install with the Extension Manager: `josuave/cairo-extensions` (pick *CairoDesktop.Weather*), or copy `CairoDesktop.Weather.dll` to the Extensions folder and restart Cairo.
- Icons from [Lucide](https://lucide.dev) (ISC). Weather data by Open-Meteo.com (CC BY 4.0).

## Update checks

Two minutes after Cairo starts, and every 12 hours after that, each manager checks GitHub for newer commits (theme repos)
or releases (extensions). It only checks: nothing is installed until you click **Update** or **Update all**.
When something is new, the Cairo menu says so (**Themes... (1 update)**, **Extensions... (2 updates)**), the manager
lists what has updates when it opens, and theme sources are marked *update available*.

Tune or turn it off in `%LOCALAPPDATA%\Cairo Desktop\GitHub\update-checks.json` (read at Cairo startup):

```json
{ "Enabled": true, "IntervalHours": 12, "FirstCheckDelaySeconds": 120 }
```

Each check makes one or two GitHub API calls per theme repo and one per extension repo. Without a token GitHub allows 60 an hour.

### Compared to Omarchy

`omarchy-theme-install <url>` git-clones one theme per repo into `~/.config/omarchy/themes/<name>` and applies it; `update` runs `git pull` in each; `remove` deletes the folder. Cairo themes are single files in one flat folder, so this extension uses a manifest instead of one clone per theme.

### Install

1. Download the zip matching your Cairo build from the [latest release](../../releases/latest):
   - `net6.0-windows`: default 64-bit installer
   - `net10.0-windows`: ARM64 installer
   - `net480`: the `_net480` installers
2. Copy the DLL (e.g. `CairoDesktop.ThemeManager.dll`) to `%LOCALAPPDATA%\Cairo Desktop\Extensions\`.
3. Restart Cairo. Uninstall by deleting the DLL.

Once the Extension Manager is installed, it can install and update the rest: **Extensions...** → `josuave/cairo-extensions`.

### Tests

UI tests run Cairo in Windows Sandbox with [xltl](https://github.com/josuave/xltl). See [tests/CairoExtensions.E2E](tests/CairoExtensions.E2E).

### Build

```sh
git clone --recursive https://github.com/josuave/cairo-extensions
dotnet build src/CairoDesktop.ThemeManager -c Release
dotnet build src/CairoDesktop.ExtensionManager -c Release
# on Linux/macOS add: -p:EnableWindowsTargeting=true
```

Builds against Cairo's own projects from the `external/cairoshell` submodule (upstream `cairoshell/cairoshell`) without copying them: only the extension DLLs are output. Needs the .NET 10 SDK.

## License

[Apache License 2.0](LICENSE), the same as [Cairo Desktop](https://github.com/cairoshell/cairoshell/blob/master/LICENSE).
