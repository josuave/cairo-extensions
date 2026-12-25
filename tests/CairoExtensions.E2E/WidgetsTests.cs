namespace CairoExtensions.E2E;

public class WidgetsTests(CairoFixture fixture) : CairoTest(fixture)
{
    [Fact]
    public async Task Clock_widget_shows_on_the_desktop()
    {
        var cairo = await LaunchCairoAsync();
        await Expect(cairo.Widget("Clock")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Turning_a_widget_off_hides_it_and_is_remembered()
    {
        var cairo = await LaunchCairoAsync();
        await Expect(cairo.Widget("Clock")).ToBeVisibleAsync();
        await cairo.CairoMenu.ClickAsync();
        await cairo.WidgetsMenuItem.ClickAsync();
        await cairo.ShowWidget("Clock").ClickAsync();
        await Expect(cairo.Widget("Clock")).Not.ToBeVisibleAsync();

        cairo = await RestartCairoAsync();
        await cairo.CairoMenu.ClickAsync();
        await cairo.WidgetsMenuItem.ClickAsync(); // Widgets is up
        await Expect(cairo.ShowWidget("Clock")).ToBeVisibleAsync();
        await Expect(cairo.Widget("Clock")).Not.ToBeVisibleAsync();
    }
}
