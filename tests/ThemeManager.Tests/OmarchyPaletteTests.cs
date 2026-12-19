using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CairoDesktop.ThemeManager;
using Xunit;

namespace ThemeManager.Tests
{
    /// <summary>
    /// One theme (Catppuccin) as Omarchy itself shipped it in each palette format, plus the
    /// SynthWave '84 repos that prompted this, which use the two ends of the format history.
    /// </summary>
    public class OmarchyPaletteTests
    {
        private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

        /// <summary>A theme folder from fixtures named "<prefix>.<file name>".</summary>
        private static Dictionary<string, string> Folder(string prefix) =>
            Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), prefix + ".*")
                .ToDictionary(f => Path.GetFileName(f).Substring(prefix.Length + 1), File.ReadAllText);

        private static Dictionary<string, string> Load(string prefix, out string source) => OmarchyPalette.Load(Folder(prefix), out source);

        [Theory]
        [InlineData("catppuccin-2026-01")]          // color0..15 + accent + active_border_color
        [InlineData("catppuccin-2026-06-purple")]   // semantic names, bg/fg, purple
        [InlineData("catppuccin-2026-06-short")]    // magenta, ANSI keys gone
        [InlineData("catppuccin-current")]          // background/foreground, dark_background, ...
        public void EveryColorsTomlGenerationResolvesToTheSameCoreColors(string prefix)
        {
            Dictionary<string, string> p = Load(prefix, out string source);

            Assert.Equal("colors.toml", source);
            Assert.Equal("1E1E2E", p["background"]);
            Assert.Equal("F38BA8", p["red"]);
            Assert.Equal("A6E3A1", p["green"]);
            Assert.Equal("F9E2AF", p["yellow"]);
            Assert.Equal("89B4FA", p["blue"]);
            Assert.Equal("F5C2E7", p["magenta"]);
            Assert.Equal("89B4FA", p["accent"]);
            Assert.Equal("dark", p["mode"]);
            Assert.NotNull(OmarchyConverter.Convert(p, "Omarchy Catppuccin", "test", out string problem));
            Assert.Null(problem);
        }

        [Fact]
        public void TheSynthwaveV2ThemeUsesItsOwnPinkAccent()
        {
            Dictionary<string, string> p = Load("synthwave84-v2", out _);

            Assert.Equal("262335", p["background"]);
            Assert.Equal("FF7EDB", p["accent"]);
            Assert.Equal("FE4450", p["red"]);
            string xaml = OmarchyConverter.Convert(p, "Omarchy Synthwave 84 V2", "test", out _);
            Assert.Contains("FF7EDB", xaml);
        }

        [Fact]
        public void APreColorsTomlThemeTakesItsAccentFromWalker()
        {
            Dictionary<string, string> p = Load("synthwave84-omacom", out string source);

            Assert.Equal("alacritty.toml", source);
            Assert.Equal("240037", p["background"]);
            Assert.Equal("FF00FF", p["accent"]); // walker.css selected-text, not the terminal blue
        }

        [Fact]
        public void AGreyHyprlandBorderIsNotTakenAsTheAccent()
        {
            var files = Folder("catppuccin-legacy");
            files.Remove("walker.css");

            Dictionary<string, string> p = OmarchyPalette.Load(files, out _);

            Assert.Equal("89B4FA", p["accent"]); // hyprland's #c6d0f5 is grey, so the terminal blue it is
        }

        [Fact]
        public void AWalkerSelectionColorThatIsTheBackgroundIsSkipped()
        {
            var files = new Dictionary<string, string>
            {
                ["alacritty.toml"] = "[colors.primary]\nbackground = \"#0A0A08\"\nforeground = \"#FFB000\"\n[colors.normal]\nred = \"#ff0000\"\ngreen = \"#00ff00\"\nblue = \"#CC9900\"\n",
                ["walker.css"] = "@define-color selected-text #0A0A08;\n",
                ["hyprland.conf"] = "general {\n    col.active_border = rgb(CC9900)\n}\n",
            };

            Assert.Equal("CC9900", OmarchyPalette.Load(files, out _)["accent"]);
        }

        [Theory]
        [InlineData("alacritty.toml")]
        [InlineData("kitty.conf")]
        public void LegacyTerminalConfigsGiveThePalette(string file)
        {
            Dictionary<string, string> raw = OmarchyPalette.Read(file, Fixture("catppuccin-legacy." + file));
            Dictionary<string, string> p = OmarchyPalette.Resolve(raw);

            Assert.Equal("1E1E2E", p["background"]);
            Assert.Equal("CDD6F4", p["foreground"]);
            Assert.Equal("F38BA8", p["red"]);
        }

        [Fact]
        public void AGhosttyConfigThatOnlyNamesABuiltInThemeHasNoPalette()
        {
            Dictionary<string, string> p = OmarchyPalette.Load(new Dictionary<string, string> { ["ghostty.conf"] = Fixture("catppuccin-legacy.ghostty.conf") }, out _);

            Assert.Null(OmarchyConverter.Convert(p, "x", "test", out string problem));
            Assert.Contains("background", problem);
        }

        [Fact]
        public void GhosttyPaletteLinesAreRead()
        {
            const string text = "background = 1e1e2e\nforeground = #cdd6f4\npalette = 1=#f38ba8\npalette = 2=#a6e3a1\nselection-background = 585b70\n";
            Dictionary<string, string> p = OmarchyPalette.Resolve(OmarchyPalette.Read("ghostty.conf", text));

            Assert.Equal("1E1E2E", p["background"]);
            Assert.Equal("F38BA8", p["red"]);
            Assert.Equal("585B70", p["selection"]);
        }

        [Theory]
        [InlineData("catppuccin-latte-current")]   // mode = "light"
        [InlineData("catppuccin-latte-2026-01")]   // no mode key: light from the background
        [InlineData("catppuccin-latte-legacy")]    // alacritty.toml + light.mode file
        public void LightThemesAreLight(string prefix)
        {
            Assert.Equal("light", Load(prefix, out _)["mode"]);
        }

        [Fact]
        public void ThemeTypeAndLightModeFileOverrideTheBackground()
        {
            var dark = new Dictionary<string, string> { ["background"] = "101010" };
            Assert.Equal("light", OmarchyPalette.Resolve(new Dictionary<string, string>(dark) { ["theme_type"] = "light" })["mode"]);
            Assert.Equal("light", OmarchyPalette.Resolve(dark, lightModeFile: true)["mode"]);
            Assert.Equal("dark", OmarchyPalette.Resolve(new Dictionary<string, string> { ["background"] = "F0F0F0", ["mode"] = "dark" })["mode"]);
        }

        [Fact]
        public void CanonicalNamesWinOverShortNames()
        {
            Dictionary<string, string> p = OmarchyPalette.Resolve(OmarchyPalette.Read("colors.toml", "bg = \"#111111\"\nbackground = \"#222222\"\n"));
            Assert.Equal("222222", p["background"]);
            Assert.Equal("222222", p["bg"]);
        }

        [Fact]
        public void MissingShadesAreDerivedLikeOmarchy()
        {
            Dictionary<string, string> p = OmarchyPalette.Resolve(new Dictionary<string, string> { ["background"] = "808080", ["red"] = "FF0000" });

            Assert.Equal("606060", p["dark_background"]);   // 25% toward black
            Assert.Equal("404040", p["darker_background"]); // 50% toward black
            Assert.Equal("FF3333", p["bright_red"]);        // 20% toward white
        }

        [Theory]
        [InlineData("#89b4fa", "89B4FA")]
        [InlineData("0x89b4fa", "89B4FA")]
        [InlineData("89b4fa", "89B4FA")]
        [InlineData("#89b4faff", "89B4FA")]
        [InlineData("#abc", "AABBCC")]
        [InlineData("rgb(137, 180, 250)", "89B4FA")]
        [InlineData("rgba(137,180,250,0.5)", "89B4FA")]
        [InlineData("rgb(89b4fa)", "89B4FA")]
        [InlineData("rgba(89b4faee)", "89B4FA")]
        [InlineData("dark", null)]
        public void ColorsAreReadInEveryFormThemesUse(string value, string expected)
        {
            Assert.Equal(expected, OmarchyPalette.Color(value));
        }

        [Fact]
        public void AlacrittyDottedAndInlineTableFormsAreRead()
        {
            const string text = "[colors]\nprimary.background = '#000000'\nprimary.foreground = \"0xffffff\"\nnormal = { black = \"#000000\", red = \"#ff0000\", green = \"#00ff00\" } # inline\n";
            Dictionary<string, string> p = OmarchyPalette.Resolve(OmarchyPalette.Read("alacritty.toml", text));

            Assert.Equal("000000", p["background"]);
            Assert.Equal("FFFFFF", p["foreground"]);
            Assert.Equal("FF0000", p["red"]);
            Assert.Equal("00FF00", p["green"]);
        }

        [Fact]
        public void ColorsTomlCommentsAndHyprlandGradientsAreHandled()
        {
            Dictionary<string, string> raw = OmarchyPalette.Read("colors.toml", "# header\naccent = \"#ff7edb\" # pink\n[extra]\nred = '#fe4450'\n");
            Assert.Equal("FF7EDB", raw["accent"]);
            Assert.Equal("FE4450", raw["red"]);

            Assert.Equal("33CCFF", OmarchyPalette.ReadAccentHint("hyprland.conf", "general {\n  col.active_border = rgba(33ccffee) rgba(00ff99ee) 45deg\n}"));
        }
    }
}
