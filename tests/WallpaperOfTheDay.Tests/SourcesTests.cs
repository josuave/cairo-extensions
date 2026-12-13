using CairoDesktop.WallpaperOfTheDay;
using System;
using System.IO;
using Xunit;

public class SourcesTests
{
    // Shape of a real HPImageArchive.aspx?format=js response (one image, tooltips trimmed).
    private const string BingJson = @"{""images"":[{""startdate"":""20261212"",""fullstartdate"":""202612120800"",""enddate"":""20261213"",
  ""url"":""/th?id=OHR.SnowyOwl_EN-US1234567890_1920x1080.jpg&rf=LaDigue_1920x1080.jpg&pid=hp"",
  ""urlbase"":""/th?id=OHR.SnowyOwl_EN-US1234567890"",
  ""copyright"":""Snowy owl in flight, Quebec, Canada (© Jim Cumming/Getty Images)"",
  ""copyrightlink"":""https://www.bing.com/search?q=snowy+owl&form=hpcapt"",
  ""title"":""Silent wings"",""quiz"":""/search?q=Bing+homepage+quiz"",""wp"":true,""hsh"":""abc"",""drk"":1,""top"":1,""bot"":1,""hs"":[]}],
  ""tooltips"":{""loading"":""Loading..."",""previous"":""Previous image""}}";

    [Fact]
    public void Bing_builds_uhd_url_and_splits_copyright()
    {
        WallpaperInfo w = WallpaperClient.ParseBing(BingJson, uhd: true);
        Assert.Equal("https://www.bing.com/th?id=OHR.SnowyOwl_EN-US1234567890_UHD.jpg", w.ImageUrl);
        Assert.Equal("Silent wings", w.Title);
        Assert.Equal("Snowy owl in flight, Quebec, Canada", w.Description);
        Assert.Equal("© Jim Cumming/Getty Images", w.Credit);
        Assert.Equal(new DateTime(2026, 12, 12), w.Date);
        Assert.Equal("bing-OHR.SnowyOwl_EN-US1234567890-uhd", w.Id);
        Assert.Equal("https://www.bing.com/search?q=snowy+owl&form=hpcapt", w.InfoUrl);
        Assert.Equal("bing-OHR.SnowyOwl_EN-US1234567890-uhd.jpg", WallpaperClient.FileNameFor(w));
    }

    [Fact]
    public void Bing_1080p_when_uhd_off_and_title_falls_back_to_description()
    {
        WallpaperInfo w = WallpaperClient.ParseBing(BingJson.Replace("Silent wings", "Info"), uhd: false);
        Assert.EndsWith("_1920x1080.jpg", w.ImageUrl);
        Assert.Equal("Snowy owl in flight, Quebec, Canada", w.Title);
        Assert.Null(w.Description);
        Assert.Equal("bing-OHR.SnowyOwl_EN-US1234567890", w.Id);
    }

    [Fact]
    public void Bing_empty_or_no_images_throws()
    {
        Assert.Throws<InvalidDataException>(() => WallpaperClient.ParseBing("", true));
        Assert.Throws<InvalidDataException>(() => WallpaperClient.ParseBing(@"{""images"":[]}", true));
    }

    // Shape of en.wikipedia.org/api/rest_v1/feed/featured/YYYY/MM/DD (only the "image" part matters).
    private const string WikimediaJson = @"{""tfa"":{},""image"":{
  ""title"":""File:Lake Bled from Osojnica_2.jpg"",
  ""thumbnail"":{""source"":""https://upload.wikimedia.org/wikipedia/commons/thumb/a/ab/Lake_Bled_from_Osojnica_2.jpg/640px-Lake_Bled_from_Osojnica_2.jpg"",""width"":640,""height"":427},
  ""image"":{""source"":""https://upload.wikimedia.org/wikipedia/commons/a/ab/Lake_Bled_from_Osojnica_2.jpg"",""width"":6000,""height"":4000},
  ""file_page"":""https://commons.wikimedia.org/wiki/File:Lake_Bled_from_Osojnica_2.jpg"",
  ""artist"":{""html"":""<a>Jane Doe</a>"",""text"":""Jane  Doe""},
  ""credit"":{""html"":""Own work"",""text"":""Own work""},
  ""license"":{""type"":""CC BY-SA 4.0"",""code"":""cc-by-sa-4.0"",""url"":""https://creativecommons.org/licenses/by-sa/4.0""},
  ""description"":{""html"":""Lake <b>Bled</b>"",""text"":""Lake Bled at dawn,\n Slovenia"",""lang"":""en""}}}";

    [Fact]
    public void Wikimedia_uses_a_3840_thumbnail_for_huge_originals()
    {
        WallpaperInfo w = WallpaperClient.ParseWikimedia(WikimediaJson, new DateTime(2026, 12, 12));
        Assert.Equal("https://upload.wikimedia.org/wikipedia/commons/thumb/a/ab/Lake_Bled_from_Osojnica_2.jpg/3840px-Lake_Bled_from_Osojnica_2.jpg", w.ImageUrl);
        Assert.Equal("Lake Bled from Osojnica 2", w.Title);
        Assert.Equal("Lake Bled at dawn, Slovenia", w.Description);
        Assert.Equal("Jane Doe · CC BY-SA 4.0", w.Credit);
        Assert.Equal("wikimedia-2026-12-12", w.Id);
        Assert.Equal("https://commons.wikimedia.org/wiki/File:Lake_Bled_from_Osojnica_2.jpg", w.InfoUrl);
    }

    [Theory]
    [InlineData("https://x/a/ab/P.jpg", "https://x/thumb/a/ab/P.jpg/640px-P.jpg", 3000, "https://x/a/ab/P.jpg")]
    [InlineData("https://x/a/ab/P.tif", "https://x/thumb/a/ab/P.tif/lossy-page1-640px-P.tif.jpg", 3000, "https://x/thumb/a/ab/P.tif/lossy-page1-1920px-P.tif.jpg")]
    [InlineData("https://x/a/ab/P.svg", "https://x/thumb/a/ab/P.svg/640px-P.svg.png", 0, "https://x/thumb/a/ab/P.svg/3840px-P.svg.png")]
    [InlineData("https://x/a/ab/P.png", null, 9000, "https://x/a/ab/P.png")]
    public void Wikimedia_picks_original_or_standard_thumbnail(string original, string thumb, int width, string expected)
    {
        Assert.Equal(expected, WallpaperClient.PickWikimediaUrl(original, thumb, width));
    }

    [Fact]
    public void Wikimedia_day_without_picture_throws()
    {
        Assert.Throws<InvalidDataException>(() => WallpaperClient.ParseWikimedia(@"{""tfa"":{}}", DateTime.Today));
    }

    [Fact]
    public void Apod_image_prefers_hdurl()
    {
        const string json = @"{""copyright"":""\nJohn Smith\n"",""date"":""2026-12-12"",""explanation"":""A comet."",""hdurl"":""https://apod.nasa.gov/apod/image/2612/comet_big.jpg"",
            ""media_type"":""image"",""service_version"":""v1"",""title"":""Comet Over Peaks"",""url"":""https://apod.nasa.gov/apod/image/2612/comet.jpg""}";
        WallpaperInfo w = WallpaperClient.ParseApod(json);
        Assert.Equal("https://apod.nasa.gov/apod/image/2612/comet_big.jpg", w.ImageUrl);
        Assert.Equal("Comet Over Peaks", w.Title);
        Assert.Equal("© John Smith", w.Credit);
        Assert.Equal("https://apod.nasa.gov/apod/ap261212.html", w.InfoUrl);
        Assert.Equal("apod-2026-12-12", w.Id);
    }

    [Fact]
    public void Apod_video_uses_thumbnail_or_throws()
    {
        const string video = @"{""date"":""2026-12-11"",""media_type"":""video"",""title"":""Spin"",""url"":""https://www.youtube.com/embed/x"",""thumbnail_url"":""https://img.youtube.com/vi/x/0.jpg""}";
        WallpaperInfo w = WallpaperClient.ParseApod(video);
        Assert.Equal("https://img.youtube.com/vi/x/0.jpg", w.ImageUrl);
        Assert.Equal("NASA (public domain)", w.Credit);
        Assert.Throws<InvalidDataException>(() => WallpaperClient.ParseApod(@"{""date"":""2026-12-11"",""media_type"":""video"",""url"":""https://www.youtube.com/embed/x""}"));
    }
}
