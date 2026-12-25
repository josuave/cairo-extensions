using System.Text.RegularExpressions;

namespace CairoExtensions.E2E;

public class SystemStatsTests(CairoFixture fixture) : CairoTest(fixture)
{
    private static readonly Regex CpuAndMemory = new(@"^CPU \d+%  RAM \d+%$");

    [Fact]
    public async Task Menu_bar_shows_network_cpu_and_memory()
    {
        var cairo = await LaunchCairoAsync();

        await Expect(cairo.SystemStats).ToBeVisibleAsync();
        await Expect(cairo.SystemStats).ToHaveTextAsync(new Regex(@"^↓ [\d.]+ [KMG]B/s  ↑ [\d.]+ [KMG]B/s  CPU \d+%  RAM \d+%$"));
    }

    [Fact]
    public async Task Desktop_widget_shows_and_can_be_turned_off()
    {
        var cairo = await LaunchCairoAsync();
        await Expect(cairo.SystemStatsWidget).ToBeVisibleAsync();

        await cairo.SystemStats.ClickAsync();
        await cairo.SystemStatsShowWidget.ClickAsync();
        await Expect(cairo.SystemStatsWidget).Not.ToBeVisibleAsync();
    }

    [Fact]
    public async Task Hiding_network_leaves_cpu_and_memory_and_is_remembered()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.SystemStats.ClickAsync();
        await cairo.SystemStatsShowNetwork.ClickAsync();
        await Expect(cairo.SystemStats).ToHaveTextAsync(CpuAndMemory);
        await cairo.SystemStats.PressAsync("Escape");

        cairo = await RestartCairoAsync();
        await Expect(cairo.SystemStats).ToHaveTextAsync(CpuAndMemory);
    }
}
