using System.Text.RegularExpressions;

namespace ThemeManager.E2E;

public class ExtensionManagerTests(CairoThemeFixture fixture) : ThemeManagerTest(fixture)
{
    private const string Sample = "CairoDesktop.SampleExtension";
    private const string SampleMenuItem = "Hello from sample extension";
    private static readonly string SampleZip = $@"{CairoThemeFixture.PackagesGuestDir}\{Sample}-net6.0-windows.zip";
    private static readonly string SampleDll = $@"{CairoThemeFixture.ExtensionsDir}\{Sample}.dll";

    [Fact]
    public async Task Extensions_menu_opens_manager_listing_installed_extensions()
    {
        var cairo = await LaunchCairoAsync();

        await cairo.OpenExtensionManagerAsync();

        await Expect(cairo.Extension("CairoDesktop.ThemeManager")).ToBeVisibleAsync();
        await Expect(cairo.Extension("CairoDesktop.ExtensionManager")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Installed_extension_loads_after_restart_and_unloads_after_remove()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenExtensionManagerAsync();

        await cairo.ExtInput.FillAsync(SampleZip);
        await cairo.ExtInstallButton.ClickAsync();
        await cairo.Dialog("Install extension?").GetByRole(ControlType.Button, "OK").ClickAsync();

        await Expect(cairo.Extension(Sample)).ToBeVisibleAsync();
        await Expect(cairo.ExtStatus).ToHaveTextAsync(new Regex($"Installed {Sample}.*Restart Cairo to load"));
        Assert.True(await GuestFileExistsAsync(SampleDll));

        cairo = await RestartCairoAsync();
        await cairo.CairoMenu.ClickAsync();
        await Expect(cairo.CairoMenu.GetByRole(ControlType.MenuItem, SampleMenuItem)).ToBeVisibleAsync();
        await cairo.CairoMenu.PressAsync("Escape");

        await cairo.OpenExtensionManagerAsync();
        await cairo.Extension(Sample).SelectAsync();
        await cairo.ExtRemoveButton.ClickAsync();
        await cairo.Dialog("Remove extension?").GetByRole(ControlType.Button, "OK").ClickAsync();
        await Expect(cairo.ExtStatus).ToHaveTextAsync(new Regex($"Removed {Sample}"));
        Assert.False(await GuestFileExistsAsync(SampleDll), "The loaded DLL should be moved out of the way.");

        cairo = await RestartCairoAsync();
        await cairo.CairoMenu.ClickAsync();
        await Expect(cairo.CairoMenu.GetByRole(ControlType.MenuItem, SampleMenuItem)).ToHaveCountAsync(0);
        await Expect(cairo.CairoMenu.GetByRole(ControlType.MenuItem, "Extensions...")).ToBeVisibleAsync();
        var leftovers = await Sandbox.RunAsync("cmd.exe", $@"/c dir /b ""{CairoThemeFixture.ExtensionsDir}\*.replaced-*""");
        Assert.NotEqual(0, leftovers.ExitCode); // nothing left to clean up
    }

    [Fact]
    public async Task Rejects_input_that_is_not_a_repo_or_package()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenExtensionManagerAsync();

        await cairo.ExtInput.FillAsync("not a repo");
        await cairo.ExtInstallButton.ClickAsync();

        await Expect(cairo.ExtStatus).ToHaveTextAsync(new Regex("Failed: Enter a GitHub repo"));
    }
}
