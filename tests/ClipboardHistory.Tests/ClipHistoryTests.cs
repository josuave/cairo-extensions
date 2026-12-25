using CairoDesktop.ClipboardHistory;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

public class ClipHistoryTests
{
    private static readonly DateTime Start = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static ClipEntry Text(string s, int minute = 0) => new ClipEntry { Kind = ClipKind.Text, Text = s, CopiedUtc = Start.AddMinutes(minute) };
    private static ClipEntry Files(params string[] f) => new ClipEntry { Kind = ClipKind.Files, Files = f };
    private static ClipEntry Image(int bytes, byte fill = 0) => new ClipEntry { Kind = ClipKind.Image, Png = Enumerable.Repeat(fill, bytes).ToArray(), Width = 1920, Height = 1080 };
    private static string[] Shown(ClipHistory h, string query = "") => h.Search(query).Select(e => e.Preview()).ToArray();

    [Fact]
    public void Newest_first_and_a_repeat_moves_up()
    {
        var h = new ClipHistory();
        h.Add(Text("a")); h.Add(Text("b")); h.Add(Text("a"));
        Assert.Equal(new[] { "a", "b" }, Shown(h));
        h.Touch(h.Recent[1]);
        Assert.Equal(new[] { "b", "a" }, Shown(h));
    }

    [Fact]
    public void Text_differing_in_case_is_kept_apart_but_paths_are_not()
    {
        Assert.False(Text("a").SameContent(Text("A")));
        Assert.True(Files(@"C:\A").SameContent(Files(@"c:\a")));
        Assert.True(Image(3).SameContent(Image(3)));
        Assert.False(Image(3).SameContent(Image(3, 1)));
        Assert.False(Text("a").SameContent(Files("a")));
    }

    [Fact]
    public void Pins_go_on_top_survive_clear_and_are_not_duplicated()
    {
        var h = new ClipHistory();
        int saves = 0;
        h.PinsChanged += (s, e) => saves++;
        h.Add(Text("a", 1)); h.Add(Text("b", 2)); h.Add(Text("c", 3));
        ClipEntry a = h.Recent[2];
        h.SetPinned(a, true);
        Assert.Equal(new[] { "a", "c", "b" }, Shown(h));
        h.Add(Text("a", 4));
        Assert.Equal(new[] { "a", "c", "b" }, Shown(h));
        Assert.Equal(1, saves);

        h.Add(Text("d", 5));
        h.SetPinned(a, false); // copied at 4, so between d and c
        Assert.Equal(new[] { "d", "a", "c", "b" }, Shown(h));

        h.SetPinned(a, true);
        h.ClearRecent();
        Assert.Equal(new[] { "a" }, Shown(h));
        h.Remove(a);
        Assert.Empty(Shown(h));
        Assert.Equal(4, saves);
    }

    [Fact]
    public void Drops_the_oldest_over_the_count_or_size_limit_but_never_pins_or_the_newest()
    {
        var h = new ClipHistory(maxEntries: 2, maxBytes: 100);
        h.Add(Text("pin"));
        h.SetPinned(h.Recent[0], true);
        h.Add(Text("a")); h.Add(Text("b")); h.Add(Text("c"));
        Assert.Equal(new[] { "pin", "c", "b" }, Shown(h));
        h.Add(Image(500));
        Assert.Equal(new[] { "pin", "Image" }, Shown(h));
        h.Add(Text("d"));
        Assert.Equal(new[] { "pin", "d" }, Shown(h));
    }

    [Fact]
    public void Search_needs_every_word_in_any_order_or_case()
    {
        var h = new ClipHistory();
        h.Add(Text("The quick\nbrown fox")); h.Add(Files(@"C:\Docs\Fox report.docx", @"C:\other.txt")); h.Add(Image(1));
        Assert.Equal(2, h.Search("FOX").Count);
        Assert.Equal(new[] { "The quick brown fox" }, Shown(h, "fox quick"));
        Assert.Equal(new[] { "Fox report.docx, other.txt" }, Shown(h, "docs"));
        Assert.Equal(new[] { "Image" }, Shown(h, "image 1920"));
        Assert.Empty(h.Search("cat"));
        Assert.Equal(3, h.Search("  ").Count);
    }

    [Theory]
    [InlineData("  a \r\n\t b  ", 10, "a b")]
    [InlineData("abcdef", 3, "abc…")]
    [InlineData("abc", 3, "abc")]
    [InlineData("ab😀c", 3, "ab…")]
    public void Preview_is_one_short_line(string text, int max, string expected) => Assert.Equal(expected, Text(text).Preview(max));

    [Fact]
    public void Details()
    {
        Assert.Equal("Just now", Text("a").Detail(Start.AddSeconds(-5)));
        Assert.Equal("59 min ago", Text("a").Detail(Start.AddMinutes(59.9)));
        Assert.Equal("23 h ago", Text("a").Detail(Start.AddHours(23.9)));
        Assert.Equal("C:", Files(@"C:\").Preview());
        Assert.StartsWith("2 files · ", Files("a", "b").Detail(DateTime.UtcNow));
        Assert.StartsWith("1920 × 1080 · ", Image(1).Detail(DateTime.UtcNow));
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(ClipboardPrivacy.Exclude, null, false)]
    [InlineData(ClipboardPrivacy.ViewerIgnore, null, false)]
    [InlineData(ClipboardPrivacy.CanInclude, new byte[] { 0, 0, 0, 0 }, false)]
    [InlineData(ClipboardPrivacy.CanInclude, new byte[] { 1, 0, 0, 0 }, true)]
    [InlineData(ClipboardPrivacy.CanInclude, null, false)] // unreadable: assume no
    [InlineData(ClipboardPrivacy.CanInclude, new byte[] { 1 }, false)]
    public void Private_copies_are_not_recorded(string format, byte[] value, bool expected) =>
        Assert.Equal(expected, ClipboardPrivacy.MayRecord(f => f == format, f => value));

    [Fact]
    public void Saved_pins_round_trip_without_the_thumbnail_and_bad_ones_are_dropped()
    {
        var html = Text("t"); html.Html = "<b>t</b>";
        var image = Image(4, 7); image.Thumbnail = new object();
        var all = new[] { html, image, Files("x"), new ClipEntry { Kind = ClipKind.Image }, new ClipEntry { Kind = ClipKind.Files, Files = new string[] { null } } };

        string json = JsonSerializer.Serialize(all);
        List<ClipEntry> back = ClipStorage.Parse(json);

        Assert.DoesNotContain("Thumbnail", json);
        Assert.Equal(3, back.Count);
        for (int i = 0; i < 3; i++) Assert.True(back[i].SameContent(all[i]));
        Assert.Equal("<b>t</b>", back[0].Html);
        Assert.Equal(Start, back[0].CopiedUtc);
        Assert.Null(ClipStorage.Parse("nonsense"));
        Assert.Null(ClipStorage.Parse(null));
    }

    [Fact]
    public void Paused_is_remembered()
    {
        string dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            Assert.False(new ClipStorage(dir).Paused);
            new ClipStorage(dir).Paused = true;
            Assert.True(new ClipStorage(dir).Paused);
            new ClipStorage(dir).Paused = false;
            Assert.False(new ClipStorage(dir).Paused);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Copied_is_raised_for_new_and_reused_entries_only()
    {
        var h = new ClipHistory();
        int copied = 0;
        h.Copied += (s, e) => copied++;
        ClipEntry a = Text("a");
        h.Add(a);
        h.Touch(a);
        Assert.Equal(2, copied);
        h.SetPinned(a, true);
        h.Remove(a);
        h.ClearRecent();
        Assert.Equal(2, copied);
    }
}
