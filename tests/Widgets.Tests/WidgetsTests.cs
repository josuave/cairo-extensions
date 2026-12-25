using CairoDesktop.WidgetContract;
using CairoDesktop.Widgets;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

public class ContractTests : IDisposable
{
    public ContractTests() => Widget.Published.Clear();
    public void Dispose() => Widget.Published.Clear();

    private static Widget Make(string id) => new Widget { Id = id, Name = id + " name", Create = () => id };

    [Fact]
    public void A_published_widget_can_be_read_back_and_withdrawn()
    {
        bool opened = false;
        var w = new Widget { Id = "A", Name = "Widget A", Create = () => "content", OpenSettings = () => opened = true, ShowByDefault = true };
        w.Publish();
        w.Publish(); // no duplicates

        Widget read = Assert.Single(Widget.Read());
        Assert.Equal(("A", "Widget A", true), (read.Id, read.Name, read.ShowByDefault));
        Assert.Equal("content", read.Create());
        read.OpenSettings();
        Assert.True(opened);

        w.Unpublish();
        Assert.Empty(Widget.Read());
    }

    [Fact]
    public void Entries_from_other_versions_work_and_broken_ones_are_skipped()
    {
        Widget.Published.Add(new Dictionary<string, object> { ["Id"] = "Min", ["Name"] = "Minimal", ["Create"] = (Func<object>)(() => 1), ["Future"] = 42 });
        Widget.Published.Add(new Dictionary<string, object> { ["Id"] = "NoContent", ["Name"] = "x" });
        Widget.Published.Add(new Dictionary<string, object> { ["Id"] = 5, ["Name"] = "x", ["Create"] = "not a function" });

        Widget only = Assert.Single(Widget.Read());
        Assert.Equal("Min", only.Id);
        Assert.False(only.ShowByDefault);
        Assert.Null(only.OpenSettings);
    }

    [Fact]
    public void The_first_of_a_repeated_id_wins()
    {
        Make("A").Publish();
        new Widget { Id = "A", Name = "Impostor", Create = () => 0 }.Publish();
        Assert.Equal("A name", Assert.Single(Widget.Read()).Name);
    }
}

public class PlacementTests
{
    private static readonly PixelRect Area = new PixelRect(0, 30, 1920, 1010);

    private static (int, int, int, int) T(PixelRect r) => (r.Left, r.Top, r.Width, r.Height);

    [Theory]
    [InlineData(100, 100, 100, 100)]     // fits: stays
    [InlineData(1900, 100, 1620, 100)]   // off the right edge
    [InlineData(100, 1000, 100, 740)]    // off the bottom
    [InlineData(-5000, -50, 0, 30)]      // its monitor is gone
    public void Clamp_keeps_it_inside(int left, int top, int expectedLeft, int expectedTop) =>
        Assert.Equal((expectedLeft, expectedTop, 300, 300), T(WidgetPlacement.Clamp(new PixelRect(left, top, 300, 300), Area)));

    [Fact]
    public void New_widgets_stack_down_from_the_top_right_then_start_a_new_column()
    {
        var taken = new List<PixelRect>();
        for (int i = 0; i < 4; i++) taken.Add(WidgetPlacement.FirstFree(300, 300, Area, taken, 24, 12));
        Assert.Equal(new[] { (1596, 54), (1596, 366), (1596, 678), (1284, 54) }, taken.Select(r => (r.Left, r.Top)));
    }

    [Fact]
    public void New_widgets_go_around_ones_the_user_placed()
    {
        PixelRect r = WidgetPlacement.FirstFree(200, 200, Area, new[] { new PixelRect(1500, 100, 400, 100) }, 24, 12);
        Assert.Equal((1696, 212), (r.Left, r.Top));
    }

    [Fact]
    public void A_full_or_tiny_screen_still_gives_a_spot_on_it()
    {
        Assert.Equal((1596, 54), At(WidgetPlacement.FirstFree(300, 300, Area, new[] { Area }, 24, 12)));
        Assert.Equal((0, 0), At(WidgetPlacement.FirstFree(300, 300, new PixelRect(0, 0, 200, 200), new PixelRect[0], 24, 12)));
    }

    private static (int, int) At(PixelRect r) => (r.Left, r.Top);

    [Fact]
    public void Snaps_to_margins_and_neighbours_within_reach_only()
    {
        var other = new PixelRect(1000, 400, 200, 100);
        PixelRect[] others = { other };
        Assert.Equal((24, 54), At(WidgetPlacement.Snap(new PixelRect(30, 45, 200, 200), Area, others, 24, 12, 14)));
        // Below its neighbour, left edges lined up.
        Assert.Equal((1000, 512), At(WidgetPlacement.Snap(new PixelRect(1008, 505, 250, 200), Area, others, 24, 12, 14)));
        Assert.Equal((600, 700), At(WidgetPlacement.Snap(new PixelRect(600, 700, 250, 200), Area, others, 24, 12, 14)));
    }
}

public class ResizeTests
{
    private static readonly PixelRect Area = new PixelRect(0, 30, 1920, 1010);

    [Fact]
    public void A_widget_keeps_the_side_nearer_the_screen_edge()
    {
        PixelRect right = WidgetPlacement.Resize(new PixelRect(1600, 54, 296, 200), 400, 300, Area);
        Assert.Equal((1496, 54, 1896), (right.Left, right.Top, right.Right));
        Assert.Equal(24, WidgetPlacement.Resize(new PixelRect(24, 54, 296, 200), 400, 300, Area).Left);
    }

    [Fact]
    public void Growing_pushes_the_ones_below_down_and_leaves_the_rest()
    {
        var grown = new PixelRect(1600, 54, 296, 300);
        PixelRect[] spots = WidgetPlacement.MakeRoom(grown, new[]
        {
            new PixelRect(1600, 478, 296, 100), // third in the column: pushed by the second
            new PixelRect(1600, 266, 296, 200), // second: 212 lower than the top, now under the grown one
            new PixelRect(24, 266, 296, 200),   // another column
        }, Area, 12);
        Assert.Equal(new[] { 578, 366, 266 }, spots.Select(s => s.Top));
    }

    [Fact]
    public void Nothing_moves_when_there_is_room()
    {
        PixelRect[] spots = WidgetPlacement.MakeRoom(new PixelRect(1600, 54, 296, 200), new[] { new PixelRect(1600, 266, 296, 200) }, Area, 12);
        Assert.Equal(266, spots[0].Top);
    }
}

public class SettingsTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");

    [Fact]
    public void Choices_survive_a_reload()
    {
        string path = TempFile();
        WidgetsSettings s = WidgetsSettings.Load(path);
        Assert.Null(s.For("Clock").Shown);
        s.Locked = true;
        WidgetState state = s.For("Clock");
        state.Shown = false;
        state.Left = -1200;
        state.Top = 40;
        state.Size = WidgetSize.Large;
        s.Save();

        s = WidgetsSettings.Load(path);
        Assert.True(s.Locked);
        state = s.For("Clock");
        Assert.Equal((false, -1200, 40, WidgetSize.Large), (state.Shown, state.Left, state.Top, state.Size));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "Widgets": null }""")]
    [InlineData("""{ "Widgets": { "Clock": null } }""")]
    public void Bad_files_start_fresh(string json)
    {
        string path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, json);
        Assert.Equal(1, WidgetsSettings.Load(path).For("Clock").Scale);
    }
}
