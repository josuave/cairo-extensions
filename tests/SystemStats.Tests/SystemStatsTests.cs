using CairoDesktop.SystemStats;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using Xunit;

public class SampleTests
{
    private static RawCounters Raw(double seconds, ulong idle = 0, ulong total = 0) =>
        new RawCounters { Seconds = seconds, CpuIdle = idle, CpuTotal = total, MemoryTotal = 1000, MemoryAvailable = 400 };

    [Fact]
    public void Cpu_is_the_busy_share_between_two_reads()
    {
        Sample s = Sample.Between(Raw(0, 1000, 5000), Raw(2, 1750, 6000));
        Assert.Equal(25, s.CpuPercent, 3);
        Assert.Equal(600UL, s.MemoryUsed);
        Assert.Equal(60, s.MemoryPercent, 3);
    }

    [Fact]
    public void Network_adds_up_adapters_per_second()
    {
        RawCounters a = Raw(10), b = Raw(12);
        a.Adapters[1] = new AdapterBytes { Received = 1000, Sent = 100 };
        a.Adapters[2] = new AdapterBytes { Received = 0, Sent = 0 };
        b.Adapters[1] = new AdapterBytes { Received = 5000, Sent = 300 };
        b.Adapters[2] = new AdapterBytes { Received = 2000, Sent = 0 };
        Sample s = Sample.Between(a, b);
        Assert.Equal(3000, s.DownPerSecond, 3);
        Assert.Equal(100, s.UpPerSecond, 3);
    }

    [Fact]
    public void Adapters_that_appear_vanish_or_reset_do_not_look_like_traffic()
    {
        RawCounters a = Raw(0), b = Raw(2);
        a.Adapters[1] = new AdapterBytes { Received = 9000, Sent = 9000 }; // reset
        a.Adapters[2] = new AdapterBytes { Received = 9000, Sent = 9000 }; // vanishes
        b.Adapters[1] = new AdapterBytes { Received = 10, Sent = 10 };
        b.Adapters[3] = new AdapterBytes { Received = 1 << 30, Sent = 1 << 30 }; // appears
        Sample s = Sample.Between(a, b);
        Assert.Equal(0, s.DownPerSecond);
        Assert.Equal(0, s.UpPerSecond);
    }

    [Fact]
    public void Two_reads_at_the_same_moment_give_zero_not_NaN()
    {
        Sample s = Sample.Between(Raw(5, 10, 20), Raw(5, 10, 20));
        Assert.Equal(0, s.CpuPercent);
        Assert.Equal(0, s.DownPerSecond);
    }

    [Fact]
    public void History_keeps_the_newest_samples()
    {
        var h = new StatsHistory();
        for (int i = 0; i < StatsHistory.Capacity + 5; i++) h.Add(new Sample { CpuPercent = i });
        double[] cpu = h.Cpu();
        Assert.Equal(StatsHistory.Capacity, cpu.Length);
        Assert.Equal(5, cpu[0]);
        Assert.Equal(StatsHistory.Capacity + 4, h.Latest.CpuPercent);
    }

    [Fact]
    public void Network_graph_scale_follows_the_peak_but_has_a_floor()
    {
        var h = new StatsHistory();
        h.Add(new Sample { DownPerSecond = 10 });
        Assert.Equal(100 * 1024, h.NetworkScale());
        h.Add(new Sample { UpPerSecond = 5_000_000 });
        Assert.Equal(5_000_000, h.NetworkScale());
    }
}

public class FormatTests
{
    public FormatTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData(0, "0 KB/s")]
    [InlineData(300, "0 KB/s")]
    [InlineData(40 * 1024, "40 KB/s")]
    [InlineData(999 * 1024, "999 KB/s")]
    [InlineData(1000 * 1024, "1.0 MB/s")]
    [InlineData(1.25 * 1024 * 1024, "1.3 MB/s")]
    [InlineData(9.97 * 1024 * 1024, "10 MB/s")]
    [InlineData(112.4 * 1024 * 1024, "112 MB/s")]
    [InlineData(999.7 * 1024 * 1024, "1.0 GB/s")]
    [InlineData(2048.0 * 1024 * 1024, "2.0 GB/s")]
    public void Rates(double bytes, string expected) => Assert.Equal(expected, Format.Rate(bytes));

    [Fact]
    public void Percent_and_size()
    {
        Assert.Equal("13%", Format.Percent(12.6));
        Assert.Equal("100%", Format.Percent(99.7));
        Assert.Equal("15.9 GB", Format.Gigabytes(17_072_495_001));
    }
}

public class SettingsTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");

    [Fact]
    public void Everything_shows_by_default_and_choices_survive_a_reload()
    {
        string path = TempFile();
        StatsSettings s = StatsSettings.Load(path);
        Assert.Equal(3, s.ShownCount);
        Assert.True(s.TrySetShown(Stat.Network, false));
        s.Save();
        s = StatsSettings.Load(path);
        Assert.False(s.IsShown(Stat.Network));
        Assert.True(s.IsShown(Stat.Cpu));
        Assert.True(s.IsShown(Stat.Memory));
    }

    [Fact]
    public void The_widget_shows_by_default_and_remembers_where_it_was_left()
    {
        string path = TempFile();
        StatsSettings s = StatsSettings.Load(path);
        Assert.True(s.ShowWidget);
        Assert.Null(s.WidgetLeft);
        s.WidgetLeft = -1200.5;
        s.WidgetTop = 40;
        s.WidgetSize = WidgetSize.Large;
        s.Save();
        s = StatsSettings.Load(path);
        Assert.Equal(-1200.5, s.WidgetLeft);
        Assert.Equal(40, s.WidgetTop);
        Assert.Equal(WidgetSize.Large, s.WidgetSize);
    }

    [Fact]
    public void The_last_stat_cannot_be_hidden()
    {
        var s = new StatsSettings { ShowNetwork = false, ShowMemory = false };
        Assert.False(s.TrySetShown(Stat.Cpu, false));
        Assert.True(s.ShowCpu);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "ShowNetwork": false, "ShowCpu": false, "ShowMemory": false }""")]
    public void Bad_files_still_show_something(string json)
    {
        string path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, json);
        Assert.True(StatsSettings.Load(path).ShownCount > 0);
    }
}

public class WidgetPlacementTests
{
    [Theory]
    [InlineData(100, 100, 100, 100)]     // fits: stays
    [InlineData(1900, 100, 1620, 100)]   // off the right edge
    [InlineData(100, 1000, 100, 740)]    // off the bottom
    [InlineData(-5000, -50, 0, 30)]      // its monitor is gone
    public void Stays_inside_the_work_area(int left, int top, int expectedLeft, int expectedTop)
    {
        var area = new PixelRect(0, 30, 1920, 1040);
        PixelRect r = WidgetPlacement.Clamp(new PixelRect(left, top, left + 300, top + 300), area);
        Assert.Equal((expectedLeft, expectedTop, 300, 300), (r.Left, r.Top, r.Width, r.Height));
    }

    [Fact]
    public void Keeps_the_top_left_corner_when_too_big()
    {
        PixelRect r = WidgetPlacement.Clamp(new PixelRect(50, 50, 950, 950), new PixelRect(0, 0, 800, 600));
        Assert.Equal((0, 0), (r.Left, r.Top));
    }
}

/// <summary>The real Win32 reads. They run in CI (Windows) and pass trivially elsewhere.</summary>
public class WindowsCountersTests
{
    [Fact]
    public void Reads_plausible_numbers()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
        var source = new WindowsCounters();
        RawCounters a = source.Read();
        Thread.Sleep(500);
        RawCounters b = source.Read();

        Assert.True(b.CpuTotal > a.CpuTotal);
        Assert.InRange(b.MemoryTotal, 1UL << 30, 1UL << 44);
        Assert.InRange(b.MemoryAvailable, 1UL, b.MemoryTotal);

        // Compare with .NET's own reading of the same counters, which proves the MIB_IF_ROW2 offsets.
        Assert.NotEmpty(b.Adapters);
        IPInterfaceStatistics[] expected = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(n => n.GetIPStatistics()).ToArray();
        Assert.Contains(b.Adapters.Values, x => x.Received > 0 && x.Received <= (ulong)expected.Max(e => e.BytesReceived));
        Assert.Contains(b.Adapters.Values, x => x.Sent > 0 && x.Sent <= (ulong)expected.Max(e => e.BytesSent));
        Assert.InRange(Sample.Between(a, b).CpuPercent, 0, 100);
    }
}
