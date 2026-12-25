using CairoDesktop.ClipboardHistory;
using System;
using Xunit;

public class ClipContentTests
{
    [Theory]
    [InlineData("just some words", ContentType.Text)]
    [InlineData("Meet at 5; bring the slides -> room 2", ContentType.Text)]
    [InlineData("see https://example.com for more", ContentType.Text)]
    [InlineData("https://example.com/a?b=c", ContentType.Link)]
    [InlineData("  http://localhost:8080  ", ContentType.Link)]
    [InlineData("file:///C:/secret.txt", ContentType.Text)]
    [InlineData("jane.doe@example.com", ContentType.Email)]
    [InlineData("@example.com", ContentType.Text)]
    [InlineData("#1E90FF", ContentType.Color)]
    [InlineData("#fab", ContentType.Color)]
    [InlineData("#123", ContentType.Text)] // an issue number
    [InlineData("rgb(30, 144, 255)", ContentType.Color)]
    [InlineData("rgb(300, 0, 0)", ContentType.Text)]
    [InlineData("var x = items.Where(i => i.Ok);", ContentType.Code)]
    [InlineData("def hello():\n    print('hi')", ContentType.Code)]
    [InlineData("{\n  \"name\": \"cairo\"\n}", ContentType.Code)]
    [InlineData("Shopping:\n- milk\n- eggs", ContentType.Text)]
    public void Recognizes(string text, ContentType expected) => Assert.Equal(expected, ClipContent.Of(text).Type);

    [Theory]
    [InlineData("#1E90FF", 0xFF1E90FF)]
    [InlineData("#fab", 0xFFFFAABB)]
    [InlineData("#1E90FF80", 0x801E90FF)] // CSS order: alpha last
    [InlineData("rgb(30, 144, 255)", 0xFF1E90FF)]
    [InlineData("rgba(30,144,255,0.5)", 0x801E90FF)]
    [InlineData("rgb(30 144 255 / 50%)", 0x801E90FF)]
    public void Reads_colors(string text, uint argb) => Assert.Equal(argb, ClipContent.Of(text).Argb);

    [Theory]
    [InlineData("https://www.example.com/", "example.com", null)]
    [InlineData("https://example.com:8443/a/b?c=1#d", "example.com:8443", "/a/b?c=1#d")]
    public void Splits_links(string text, string domain, string path)
    {
        ClipContent c = ClipContent.Of(text);
        Assert.Equal(domain, c.Domain);
        Assert.Equal(path, c.Path);
    }

    [Fact]
    public void Snippets_lose_shared_indentation()
    {
        Assert.Equal("if (x)\n    y();", ClipContent.Snippet("\r\n\tif (x)\r\n\t\ty();\r\n", 5));
        Assert.Equal("a\nb", ClipContent.Snippet("a\nb\nc", 2));
        Assert.Equal(2, ClipContent.LineCount("a\nb\n"));
    }

    [Fact]
    public void Details_say_what_it_is()
    {
        string Detail(string text) => new ClipEntry { Text = text }.Detail(DateTime.UtcNow);
        Assert.Equal("/a · Just now", Detail("https://example.com/a"));
        Assert.Equal("Link · Just now", Detail("https://example.com"));
        Assert.Equal("Color · Just now", Detail("#1E90FF"));
        Assert.Equal("Code · 3 lines · Just now", Detail("{\n  \"a\": 1\n}"));
    }

    [Fact]
    public void Huge_text_is_quick()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        ClipContent.Of(new string('a', 1000000));
        ClipContent.Of(new string(' ', 3999) + "x");
        ClipContent.Of("<" + new string('a', 3999));
        ClipContent.Of("SELECT " + new string('\n', 3900) + "x");
        Assert.True(clock.ElapsedMilliseconds < 2000, clock.ElapsedMilliseconds + " ms");
    }
}
