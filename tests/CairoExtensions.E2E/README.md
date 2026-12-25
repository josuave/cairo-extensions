# Cairo extensions E2E tests

UI tests for the extensions with [xltl](https://github.com/josuave/xltl): each run boots a Windows Sandbox,
starts Cairo with the extensions installed, and drives it through UI Automation.

| Test | Checks |
|---|---|
| `Cairo_menu_has_Themes_item_that_opens_the_manager` | Extension loads; **Themes...** in the Cairo menu opens the window |
| `Installs_a_repo_folder_and_lists_its_themes` | Install from a `/tree/<tag>/<folder>` URL (Cairo's own stock themes); reserved `Cairo.xaml` skipped |
| `Apply_sets_the_theme_and_Remove_falls_back_to_Default` | Apply writes `Theme` to settings.json; Remove deletes files and resets to Default |
| `Selecting_a_theme_previews_it_on_the_window_without_applying` | Selecting a theme redraws the window in its colors; settings untouched until Apply |
| `Update_reports_up_to_date_for_a_pinned_tag` | Update compares commits |
| `Background_check_flags_an_outdated_repo_in_the_menu_until_updated` | Startup check marks **Themes... (1 update)** and lists the repo in the manager; Update all clears the menu label |
| `Rejects_text_that_is_not_a_GitHub_repo` | Bad input fails cleanly, nothing written |
| `Menu_bar_shows_weather_and_asks_for_a_location_first` | Weather loads into the menu bar; no location yet |
| `Choosing_a_city_shows_its_temperature_and_saves_it` | Search a city in Weather settings, pick it: the bar shows a temperature (live Open-Meteo), settings persist across restart, dropdown opens |
| `Weather_widget_shows_on_the_desktop` | Weather publishes its widget and Widgets shows it |
| `Clock_widget_shows_on_the_desktop` | Widgets loads and shows its own clock |
| `Turning_a_widget_off_hides_it_and_is_remembered` | **Widgets...** window turns one off; it stays off after a restart |
| `Menu_bar_shows_network_cpu_and_memory` | System Stats loads into the menu bar and shows live numbers |
| `Desktop_widget_shows` | System Stats publishes its widget and Widgets shows it |
| `Hiding_network_leaves_cpu_and_memory_and_is_remembered` | The dropdown choice changes the bar and survives a restart |
| `Lists_searches_and_copies_back` | Clipboard History lists text, files and images; search and Enter put an entry back on the clipboard |
| `Skips_copies_marked_private` | A copy flagged with `ExcludeClipboardContentFromMonitorProcessing` never shows up |
| `Pins_survive_a_restart_and_nothing_else_does` | Pinned entries come back after a Cairo restart, unpinned ones don't |
| `Typing_goes_to_the_search_box_and_the_buttons_work` | The search box has focus on open; Remove, Pause/Resume and Clear unpinned |
| `Shows_each_kind_of_content` | A link, color, code, email, files, image and pin in dark and light themes; saves screenshots when `THEMEMANAGER_SCREENSHOTS` is set |
| `Drags_an_image_and_a_file_into_a_folder` | Real mouse drags into an Explorer folder: the image arrives as a PNG, the file as a copy; the list and clipboard are unchanged |
| `Drags_text_and_Escape_cancels` | Text dropped in a text box; Esc cancels and the dropdown opens again; the row buttons don't start a drag; a click still copies |
| `Cairos_desktop_cannot_move_the_original` | Cairo's desktop, which moves dropped files, can only copy ours (with Ctrl) |

## Run

Needs the [xltl requirements](https://github.com/josuave/xltl#requirements): Windows 11 24H2+ with Windows Sandbox, .NET 11 SDK,
an unlocked desktop. The sandbox needs internet (it downloads from GitHub).

```powershell
./build-cairo.ps1            # publishes Cairo v0.4.434 (the submodule) self-contained (net6) to .cairo/publish
$env:XLTL_E2E = '1'
dotnet test
# one class: dotnet test --filter-class CairoExtensions.E2E.WeatherTests
```

Building the tests also builds the extension (`net6.0-windows`, matching the self-contained Cairo) and maps it into the sandbox.
Override with `CAIRO_DIR` / `THEMEMANAGER_DIR` / `SYSTEMSTATS_DIR` / `WIDGETS_DIR` / `CLIPBOARDHISTORY_DIR`. Without `XLTL_E2E=1` every test is skipped.

Against an xltl checkout (current main) instead of the [nuget.org package](https://www.nuget.org/packages/Xltl.Xunit): `dotnet test -p:XltlSource=C:\src\xltl`.
Failure screenshots and traces land in `bin/<config>/net11.0-windows/artifacts/<sandbox id>/`.
