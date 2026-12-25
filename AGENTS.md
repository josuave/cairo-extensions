# AGENTS.md

Guidance for coding agents (and humans) working in this repo. Extensions for [Cairo Desktop](https://github.com/cairoshell/cairoshell), a WPF desktop shell for Windows. User-facing docs are in [README.md](README.md).

## Public repo rules

This repo is public. In commits, PR titles/bodies and comments:

- Don't link anything reviewers can't open: AI tool sessions or chats (whatever tool you use), private trackers, internal docs, "requested in thread X" lines, session-URL commit trailers. A link only you can follow means nothing to a reviewer. Put the context they need in the PR itself.
- Saying a change was AI-assisted (e.g. "Generated with <tool>") and `Co-Authored-By:` trailers are fine.
- No secrets, tokens or personal emails. Secret scanning and push protection are on.

`main` is protected: every change goes through a PR, and the `build` check must pass. No force-push or direct push to `main`.

## Layout

```
src/<Name>/                 one folder per extension (CairoDesktop.<Name>), one DLL each
src/Shared/                 code compiled into several extensions (namespace CairoDesktop.ManagerCommon), linked via <Compile Include="..\Shared\*.cs">
src/Shared/Widgets/         the desktop widget contract (namespace CairoDesktop.WidgetContract), linked by every extension that publishes one
tests/SampleExtension/      minimal example extension
tests/CairoExtensions.E2E/  UI tests in Windows Sandbox (xltl)
external/cairoshell/        git submodule of upstream cairoshell/cairoshell
CairoExtensions.slnx        solution
.github/workflows/          build.yml (every push/PR), release.yml (v* tags), e2e.yml (manual, self-hosted)
```

Extensions build against Cairo's own projects in the submodule, referenced through the `$(CairoSource)` MSBuild property (defaults to `external/cairoshell/Cairo Desktop/`). References use `Private="false"` and `CopyLocalLockFileAssemblies=false`: Cairo ships every dependency, so only the extension's own DLL is output. Don't edit the submodule; change extensions instead.

## How extensions load

- Cairo scans `<install dir>\Extensions\` and `%LOCALAPPDATA%\Cairo Desktop\Extensions\` for `*.dll` and loads them with MEF.
- Each extension has one class with `[Export(typeof(IDependencyRegistrant))]` that registers services, e.g. `registrar.AddSingleton<IShellExtension, MyShellExtension>()`.
- `IShellExtension.Start()`/`Stop()` add and remove UI: Cairo menu items (`ICairoApplication.CairoMenu`), menu bar extras (`ICairoApplication.MenuBarExtensions`, usually a `UserControlMenuBarExtension`), commands (`ICairoCommand`; an `Info` implementing `ICairoShellItemCommandInfo` shows in desktop/stack file context menus). `UserControlMenuBarExtension` and `ICairoShellItemCommandInfo` live in `CairoDesktop.Infrastructure`, which needs an extra `ProjectReference` (same attributes as the others).
- Constructor parameters are injected from Cairo's container (`ICairoApplication`, `IThemeService`, `Settings`, ...).
- See `tests/SampleExtension/SampleExtension.cs` for the smallest working example.

## Desktop widgets

Any extension can put a widget on the desktop. `src/CairoDesktop.Widgets` shows them and handles the panel, theme colors, dragging, snapping, size, position and on/off; the extension only supplies the content.

1. Link the contract: `<Compile Include="..\Shared\Widgets\*.cs" Link="Shared\%(Filename)%(Extension)" />`.
2. In `Start()`: `_widget = new Widget { Id = "Weather", Name = "Weather", Create = () => new WeatherWidget(_service) }; _widget.Publish();`. In `Stop()`: `_widget.Unpublish()`.
3. `Create` returns any WPF element. Text inherits the theme's color. Give it a fixed width (220 lines up with the others) and subscribe to events on `Loaded`, unsubscribe on `Unloaded`.

The contract is source code passed around as BCL types, not a shared DLL: Cairo's loader gives up on all remaining extensions if one of them is missing a reference. Only add keys to it, never rename or retype them, because extensions built at different times run together.

## Target frameworks

Every extension targets `net480;net6.0-windows;net10.0-windows`, matching Cairo's builds:

| TFM | Cairo build |
|---|---|
| `net6.0-windows` | default x64 installer |
| `net10.0-windows` | ARM64 installer |
| `net480` | `_net480` installers |

Code must compile on all three (C# `LangVersion latest`, `Nullable disable`). For net480, add framework references (`System.ComponentModel.Composition`, `System.Net.Http`, ...); for the others, `System.ComponentModel.Composition` comes from NuGet with `ExcludeAssets="runtime"`. Copy the csproj of an existing extension.

## Build

Needs the .NET 10 SDK.

```sh
git clone --recursive https://github.com/josuave/cairo-extensions
dotnet build src/CairoDesktop.ThemeManager -c Release
```

On Linux/macOS (CI and cloud agents):

```sh
git submodule update --init
git -C external/cairoshell fetch --unshallow   # Cairo uses Nerdbank.GitVersioning, which needs history
dotnet build src/<Name> -c Release -p:EnableWindowsTargeting=true
```

WPF builds there but can't run, so UI behavior can only be verified on Windows. Output: `src/<Name>/bin/Release/<tfm>/<Name>.dll`.

## Tests

- Unit tests, where an extension has them, live in `tests/<Name>.Tests/` and should run cross-platform with `dotnet test` (add `-p:EnableWindowsTargeting=true` on Linux). Keep logic that can be tested out of WPF types.
- E2E: `tests/CairoExtensions.E2E` boots Windows Sandbox, starts Cairo with the extensions installed and drives it via UI Automation ([xltl](https://github.com/josuave/xltl)). Needs Windows 11 24H2+, Windows Sandbox, .NET 11 SDK and an unlocked desktop; run `./build-cairo.ps1`, then `XLTL_E2E=1 dotnet test`. Without `XLTL_E2E=1` every test is skipped. The `E2E` workflow runs it on a self-hosted runner, manually. See its [README](tests/CairoExtensions.E2E/README.md).

## Adding an extension

1. Create `src/CairoDesktop.<Name>/` with a csproj copied from an existing extension (same TFMs, `$(CairoSource)` references, `CopyLocalLockFileAssemblies=false`), a registrant and an `IShellExtension`.
2. Add the project to `CairoExtensions.slnx` under `/src/`.
3. `.github/workflows/build.yml`: add a `dotnet build` line (the upload-artifact paths already match `CairoDesktop.*.dll`) and a `dotnet test` line for any unit test project.
4. `.github/workflows/release.yml`: add the name to the `foreach ($name in ...)` list.
5. `README.md`: add a row to the extensions table and a section describing it, including any security notes.
6. Add E2E tests if it has UI, unit tests for logic.

## Releases

Push a `v*` tag (e.g. `v0.3.0`) on `main`. `release.yml` builds each extension and publishes `<Name>-<tfm>.zip` per TFM to a GitHub release. Cairo's Extension Manager (not in this repo) installs from these assets by name, so keep that naming.

## Conventions

- Keep extensions self-contained: no new runtime dependencies Cairo doesn't already ship.
- Per-user data goes under `%LOCALAPPDATA%\Cairo Desktop\<Name>\`. Secrets (e.g. GitHub tokens) are stored with DPAPI via `src/Shared/TokenStore.cs`.
- Network or file actions that change the system run only on an explicit user action; background work only checks.
- Update the README when user-visible behavior changes.

## Skills and commands

None yet. Reusable agent skills and commands will be added here once they prove universally useful. When adding one, put it in the agent's conventional folder (e.g. `.claude/skills/<name>/SKILL.md`, `.claude/commands/<name>.md`) and list it in this section with a one-line description.
