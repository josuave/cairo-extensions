# cairo-extensions

Extensions for [Cairo Desktop](https://github.com/cairoshell/cairoshell).

Cairo loads any DLL in `%LOCALAPPDATA%\Cairo Desktop\Extensions\` (or `<install dir>\Extensions\`) that MEF-exports an `IDependencyRegistrant`.

| Extension | What it does |
|---|---|
| [Theme Manager](src/CairoDesktop.ThemeManager) | Install, update and remove themes from a GitHub repo, Omarchy-style |
| [Weather](src/CairoDesktop.Weather) | Current conditions in the menu bar, with an hourly and 7-day forecast dropdown |
| [Now Playing](src/CairoDesktop.NowPlaying) | Current track in the menu bar, with album art, seek bar and playback controls in its dropdown |
| [System Stats](src/CairoDesktop.SystemStats) | CPU, memory and network speed in the menu bar and as a desktop widget |
| [Widgets](src/CairoDesktop.Widgets) | Desktop widgets: a clock, plus those of the other extensions |

Theme Manager checks GitHub for updates in the background (see [Update checks](#update-checks)).

The Extension Manager that used to live here is moving into Cairo itself. The last standalone build is in [v0.1.0](../../releases/tag/v0.1.0).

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

## Weather

Puts the current conditions in the menu bar (line icon + temperature). Click it for a forecast card: conditions, feels like, high/low, humidity, wind, rain chance, the next 12 hours, 7 days with temperature range bars, and sunrise/sunset. Everything is drawn with the current Cairo theme's brushes.

- Based on Cairo's [Weather sample](https://github.com/cairoshell/CairoExtensionSamples/tree/master/WeatherNet6), rebuilt on [Open-Meteo](https://open-meteo.com): **no API key or account**, and no Windows location permission. Pick your place in **Weather settings...** (search by city name).
- Extra details in the card: UV index, US air quality index (AQI), pressure and visibility.
- **Saved places**: every place you pick is remembered (up to 8). Switch between them from the dropdown or the settings window.
- Units: Automatic (from your Windows region), °F/mph, or °C/km/h.
- Menu bar: temperature, conditions + temperature, feels like, or high/low. Or **Cycle** through the stats you pick (temperature, feels like, high/low, humidity, wind, rain chance, UV, air quality) every 3–20 seconds, with a choice of transition (Drift, Fade, Slide, Roll, Flip, Blur, Random or None; picking one plays it once on the bar; optionally the icon animates too). It holds still while you hover or the dropdown is open. The icon sits right of the text by default, so it stays pinned next to the tray while the text changes width; it can also go on the left or be hidden.
- Refreshes every 5, 10, 15 (default), 30 or 60 minutes. If the network drops it keeps the last forecast (dimmed) and retries sooner.
- With [Widgets](#widgets) installed there is a desktop widget too: conditions now and the next hours.
- Settings: `%LOCALAPPDATA%\Cairo Desktop\Weather\settings.json`. One shared fetch feeds every menu bar on multi-monitor setups.
- Install: copy `CairoDesktop.Weather.dll` to the Extensions folder and restart Cairo (see [Install](#install)).
- Icons from [Lucide](https://lucide.dev) (ISC). Weather data by Open-Meteo.com (CC BY 4.0).

## Now Playing

Shows the current track in the menu bar, with a small album cover and a thin progress line. Click it for large album art on a background tinted with its colors, a seek bar, and previous / play-pause / next, shuffle and repeat. Middle-click the bar to play or pause.

- Works with anything that shows up in Windows' own media controls: Spotify, browsers, Media Player and most others. No accounts or API keys.
- Follows the player Windows considers current, the same one your keyboard's media keys control. When several are open, pick one from the dropdown; it goes back to Automatic when that player closes.
- **Menu bar options** in the dropdown: title and artist, title only, artist only, or **Cycle** through title, artist and album (holds still while you hover); album art, a music note or no icon; progress line; hide when paused.
- Dimmed while paused, hidden when nothing is playing.
- With [Widgets](#widgets) installed there is a desktop widget too: cover, title, artist and playback buttons.
- What works depends on the player. Seek bar, shuffle and repeat only appear when it offers them, and buttons it doesn't support are greyed out.
- Needs Windows 10 version 1809 or later. On older versions it stays hidden.
- Makes no network requests. Settings: `%LOCALAPPDATA%\Cairo Desktop\NowPlaying\settings.json`.

## System Stats

Shows network speed, CPU and memory use in the menu bar, updated every 2 seconds. Click it for graphs of the last two minutes, memory in GB and a shortcut to Task Manager. With [Widgets](#widgets) installed there is a desktop widget too: CPU and memory rings over a network graph.

- Choose what the menu bar shows with **CPU**, **Memory** and **Network in menu bar** in the dropdown. At least one stays on. Saved to `%LOCALAPPDATA%\Cairo Desktop\SystemStats\settings.json`.
- In the dropdown's network graph the solid line is download and the dashed line is upload. Speeds are in bytes (MB/s), so 8 times smaller than the bits Task Manager shows (Mbps).
- Network counts physical adapters only, so VPN and virtual switch traffic isn't counted twice.
- CPU is the share of time the processors were busy. Task Manager also weighs in clock speed, so its number can differ.
- Reads local Windows counters only: nothing is sent anywhere and it needs no admin rights.
- Install: copy `CairoDesktop.SystemStats.dll` to the Extensions folder and restart Cairo (see [Install](#install)).

## Widgets

Puts widgets on the desktop, under your windows, in the current Cairo theme's colors. It comes with a clock, and shows the widgets of the other extensions you have installed.

- **Widgets...** in the Cairo menu turns each one on or off.
- Drag a widget to move it. It snaps to the screen edges and to other widgets. Right-click it for its size, its settings, to lock all widgets or to hide it.
- New widgets line up from the top right. Once you move one, the others stay put too. If a monitor goes away, its widgets move to one that is left, and return when it does.
- Settings: `%LOCALAPPDATA%\Cairo Desktop\Widgets\settings.json`.
- Install: copy `CairoDesktop.Widgets.dll` to the Extensions folder and restart Cairo (see [Install](#install)).
- Writing an extension? See [Desktop widgets](AGENTS.md#desktop-widgets) for how to publish one.

## Update checks

Two minutes after Cairo starts, and every 12 hours after that, the Theme Manager checks GitHub for newer commits in your theme repos.
It only checks: nothing is installed until you click **Update** or **Update all**.
When something is new, the Cairo menu says so (**Themes... (1 update)**), the manager
lists what has updates when it opens, and theme sources are marked *update available*.

Tune or turn it off in `%LOCALAPPDATA%\Cairo Desktop\GitHub\update-checks.json` (read at Cairo startup):

```json
{ "Enabled": true, "IntervalHours": 12, "FirstCheckDelaySeconds": 120 }
```

Each check makes one or two GitHub API calls per theme repo. Without a token GitHub allows 60 an hour.

### Compared to Omarchy

`omarchy-theme-install <url>` git-clones one theme per repo into `~/.config/omarchy/themes/<name>` and applies it; `update` runs `git pull` in each; `remove` deletes the folder. Cairo themes are single files in one flat folder, so this extension uses a manifest instead of one clone per theme.

### Install

1. Download the zip matching your Cairo build from the [latest release](../../releases/latest):
   - `net6.0-windows`: default 64-bit installer
   - `net10.0-windows`: ARM64 installer
   - `net480`: the `_net480` installers
2. Copy the DLL (e.g. `CairoDesktop.ThemeManager.dll`) to `%LOCALAPPDATA%\Cairo Desktop\Extensions\`.
3. Restart Cairo. Uninstall by deleting the DLL.

### Tests

UI tests run Cairo in Windows Sandbox with [xltl](https://github.com/josuave/xltl). See [tests/CairoExtensions.E2E](tests/CairoExtensions.E2E).

### Build

```sh
git clone --recursive https://github.com/josuave/cairo-extensions
dotnet build src/CairoDesktop.ThemeManager -c Release
# on Linux/macOS add: -p:EnableWindowsTargeting=true
```

Builds against Cairo's own projects from the `external/cairoshell` submodule (upstream `cairoshell/cairoshell`) without copying them: only the extension DLLs are output. Needs the .NET 10 SDK.

## License

[Apache License 2.0](LICENSE), the same as [Cairo Desktop](https://github.com/cairoshell/cairoshell/blob/master/LICENSE).
