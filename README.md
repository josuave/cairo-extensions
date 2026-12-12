# cairo-extensions

Extensions for [Cairo Desktop](https://github.com/cairoshell/cairoshell).

Cairo loads any DLL in `%LOCALAPPDATA%\Cairo Desktop\Extensions\` (or `<install dir>\Extensions\`) that MEF-exports an `IDependencyRegistrant`.

| Extension | What it does |
|---|---|
| [Theme Manager](src/CairoDesktop.ThemeManager) | Install, update and remove themes from a GitHub repo, Omarchy-style |

## Theme Manager

Adds **Themes...** to the Cairo menu. Paste a GitHub repo, click Install, click a theme to preview it on the manager window (drawn with Cairo's theme brushes, with color swatches per theme), then Apply.

- Accepts `owner/repo`, `https://github.com/owner/repo`, or `https://github.com/owner/repo/tree/<branch>/<folder>` to install just one folder.
- Downloads the repo zip (no git needed) and copies every `.xaml` `ResourceDictionary` into `%LOCALAPPDATA%\Cairo Desktop\Themes\`. One repo can hold many themes.
- Keeps `%LOCALAPPDATA%\Cairo Desktop\ThemeManager\repos.json` (repo, branch, commit, files), so it can:
  - **Update**: compare the branch head with the installed commit, re-download if changed, delete themes removed upstream, reload the current theme.
  - **Remove**: delete exactly the files that repo installed. Falls back to Default if the current theme goes.
- **Apply** sets Cairo's `Theme` setting (Cairo reloads live; some parts need **Restart Cairo**).
- **Private repos**: click *GitHub token...* and paste a fine-grained token with read-only *Contents* access. Stored encrypted with Windows DPAPI.
- Skips files whose name another repo already installed, reserved names (`Cairo`, `Default`), and backs up a hand-installed theme it overwrites (`.xaml.bak`).

**Security:** theme XAML can instantiate .NET types when Cairo loads it. The installer rejects obvious risks (`ObjectDataProvider`, `x:Code`, code namespaces other than `System`/Cairo/ManagedShell), but it is not a sandbox. Install only repos you trust.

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
