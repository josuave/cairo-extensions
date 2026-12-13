# Theme Manager E2E tests

UI tests for the Theme Manager, Extension Manager, Weather and Wallpaper of the Day extensions with [xltl](https://github.com/josuave/xltl): each run boots a Windows Sandbox,
starts Cairo with the extension installed, and drives it through UI Automation.

| Test | Checks |
|---|---|
| `Cairo_menu_has_Themes_item_that_opens_the_manager` | Extension loads; **Themes...** in the Cairo menu opens the window |
| `Installs_a_repo_folder_and_lists_its_themes` | Install from a `/tree/<tag>/<folder>` URL (Cairo's own stock themes); reserved `Cairo.xaml` skipped |
| `Apply_sets_the_theme_and_Remove_falls_back_to_Default` | Apply writes `Theme` to settings.json; Remove deletes files and resets to Default |
| `Selecting_a_theme_previews_it_on_the_window_without_applying` | Selecting a theme redraws the window in its colors; settings untouched until Apply |
| `Update_reports_up_to_date_for_a_pinned_tag` | Update compares commits |
| `Rejects_text_that_is_not_a_GitHub_repo` | Bad input fails cleanly, nothing written |
| `Extensions_menu_opens_manager_listing_installed_extensions` | **Extensions...** opens the Extension Manager; both managers listed |
| `Installed_extension_loads_after_restart_and_unloads_after_remove` | Install the sample extension from a zip, restart: its menu item appears; remove, restart: gone, no leftovers |
| `Rejects_input_that_is_not_a_repo_or_package` | Bad input fails cleanly |
| `Menu_bar_shows_weather_and_asks_for_a_location_first` | Weather loads into the menu bar; no location yet |
| `Choosing_a_city_shows_its_temperature_and_saves_it` | Search a city in Weather settings, pick it: the bar shows a temperature (live Open-Meteo), settings persist across restart, dropdown opens |
| `Sets_todays_Bing_picture_on_Cairo_and_Windows` | Wallpaper of the Day downloads Bing's picture and sets Cairo's image background and the Windows wallpaper; menu bar item named after it |
| `Previous_day_switches_to_yesterdays_picture` | Dropdown opens with the picture card; **Previous day** puts yesterday's picture on the desktop |
| `Switch_to_Wikimedia_then_turn_off_restores_the_old_background` | Source switch fetches Wikimedia's Picture of the Day; turning it off restores Cairo's and Windows' previous background |

## Run

Needs the [xltl requirements](https://github.com/josuave/xltl#requirements): Windows 11 24H2+ with Windows Sandbox, .NET 11 SDK,
an unlocked desktop. The sandbox needs internet (it downloads from GitHub).

```powershell
# once: credentials for the private xltl feed (token with read:packages)
dotnet nuget update source xltl --configfile nuget.config --username <github-user> --password <token> --store-password-in-clear-text

./build-cairo.ps1            # publishes Cairo v0.4.434 (the submodule) self-contained (net6) to .cairo/publish
$env:XLTL_E2E = '1'
dotnet test
# one class: dotnet test --filter-class ThemeManager.E2E.WeatherTests
```

Building the tests also builds the extension (`net6.0-windows`, matching the self-contained Cairo) and maps it into the sandbox.
Override with `CAIRO_DIR` / `THEMEMANAGER_DIR`. Without `XLTL_E2E=1` every test is skipped.

Against an xltl checkout (current main) instead of the package feed: `dotnet test -p:XltlSource=C:\src\xltl`.
Failure screenshots and traces land in `bin/<config>/net11.0-windows/artifacts/<sandbox id>/`.
