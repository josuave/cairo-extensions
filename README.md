# cairo-extensions

Extensions for [Cairo Desktop](https://github.com/cairoshell/cairoshell).

Cairo loads any DLL in `%LOCALAPPDATA%\Cairo Desktop\Extensions\` (or `<install dir>\Extensions\`) that MEF-exports an `IDependencyRegistrant`.

| Extension | What it does |
|---|---|
| [Theme Manager](src/CairoDesktop.ThemeManager) | Install, update and remove themes from a GitHub repo, Omarchy-style |
| [Extension Manager](src/CairoDesktop.ExtensionManager) | Install, update and remove extensions from GitHub releases or a .zip/.dll |
| [MCP Server](src/CairoDesktop.Mcp) (preview) | Lets Claude and other MCP clients on your PC read and control Cairo |

The two managers check GitHub for updates in the background (see [Update checks](#update-checks)).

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

## MCP Server (preview)

Adds **MCP Server...** to the Cairo menu. It runs a [Model Context Protocol](https://modelcontextprotocol.io) server inside Cairo so Claude (or any MCP client on the same PC) can use Cairo.

- **Off by default.** Click **Turn on** in the window. It listens on `http://localhost:47811/mcp` (Streamable HTTP, JSON responses). Change the port in the window if 47811 is taken.
- **Claude Code:** click *Copy Claude Code command* and run it (`claude mcp add --transport http cairo http://localhost:47811/mcp --header "Authorization: Bearer <token>"`).
- **Claude Desktop:** click *Copy Claude Desktop config* and merge it into `claude_desktop_config.json`, then fully quit and reopen Claude Desktop. It bridges through [`mcp-remote`](https://www.npmjs.com/package/mcp-remote), so Node.js is needed. Keep the header as `Authorization:${CAIRO_MCP_TOKEN}` with `Bearer <token>` in the env var: npx on Windows splits arguments at spaces.

| Tool | Does | Default |
|---|---|---|
| `get_cairo_info` | Version, runtime, current theme, loaded extensions | Allow |
| `list_commands` | Every Cairo command (built-in and from extensions) with parameters | Allow |
| `invoke_command` | Runs a command, e.g. `OpenCairoSettings`, `ToggleSearch`, `OpenLocation {"Path": "C:\\"}` | Ask |
| `list_themes` / `set_theme` | Installed themes; switch theme live | Allow / Ask |
| `get_settings` / `set_setting` | Read Cairo's settings; change bool, number, text and option settings | Allow / Ask |
| `list_windows` / `focus_window` / `minimize_window` | Windows on Cairo's taskbar | Allow / Ask / Ask |
| `list_apps` / `launch_app` | Apps in Cairo's Programs menu; start one by name | Allow / Ask |

### Controls

- **Off / Ask / Allow per tool**, as a three-button switch on each row, grouped into *Reads only* and *Makes changes*. *Set all* buttons: Read only, Ask before changes (default), Everything off. *Off* hides the tool from clients. *Ask* shows a popup in Cairo naming what will happen (e.g. "Window: Untitled - Notepad (Notepad.exe)") before each call; Deny is the highlighted default, it auto-denies after 60 s, and the popup doesn't take keyboard focus. *Always allow this tool* switches it to Allow.
- **Blocked commands:** a checklist of every command Cairo has. `ExitCairo, Restart, ShutDown, LogOff, Sleep, Hibernate, Lock, DeleteFile` are ticked by default.
- **Protected settings:** `set_setting` can't change `FileManager`, `DesktopDirectory`, background image/video paths, `EnableMenuBar`, `EnableWinKey`, `ForceSoftwareRendering`, `LogSeverity` or `Language` unless you tick that setting in the window. (`FileManager` is a program Cairo runs; hiding the menu bar would hide this window.)
- `launch_app` only starts apps already in Cairo's Programs menu, never an arbitrary path.

### Security model

- Listens on `localhost` only. Every request needs the bearer token: 32 random bytes, stored with DPAPI in `%LOCALAPPDATA%\Cairo Desktop\Mcp\token.bin`. *New token* rotates it.
- Requests with a browser `Origin` other than localhost are refused (DNS-rebinding protection). Bodies over 1 MB are refused.
- Every tool call is written to `%LOCALAPPDATA%\Cairo Desktop\Mcp\audit.log` (arguments and result, rolled at 1 MB); server start/stop and refused requests go to Cairo's log. The token is never logged.
- **What it doesn't protect against:** any program running as you can read the token (Claude Desktop's config holds it in plain text) and then drive Cairo within the tools you allow. An AI client can also be steered by text it reads (a web page, a file) into calling tools, which is what *Ask* is for. Keep write tools on Ask unless you trust everything the client reads.

Settings live in `%LOCALAPPDATA%\Cairo Desktop\Mcp\settings.json`.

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
