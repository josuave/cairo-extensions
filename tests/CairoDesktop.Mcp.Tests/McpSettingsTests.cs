using System.Text.Json;
using Xunit;

namespace CairoDesktop.Mcp.Tests
{
    public class McpSettingsTests
    {
        private static McpTool Tool(string name, bool readOnly) => new McpTool(name, name, "", null, readOnly, false, _ => null);

        [Fact]
        public void Defaults_ReadOnlyAllow_WritesAsk()
        {
            var s = new McpSettings();
            Assert.Equal(ToolMode.Allow, s.GetMode(Tool("list_themes", true)));
            Assert.Equal(ToolMode.Ask, s.GetMode(Tool("set_theme", false)));
            Assert.False(s.Enabled);
        }

        [Fact]
        public void SetMode_StoresOnlyNonDefaults()
        {
            var s = new McpSettings();
            var t = Tool("set_theme", false);
            s.SetMode(t, ToolMode.Allow);
            Assert.Equal(ToolMode.Allow, s.GetMode(t));
            s.SetMode(t, ToolMode.Ask);
            Assert.Empty(s.ToolModes);
            s.SetMode(t, ToolMode.Off);
            Assert.Equal(ToolMode.Off, s.GetMode(t));
        }

        [Fact]
        public void SensitiveSettings_NeedAllowAll()
        {
            var s = new McpSettings();
            Assert.True(s.IsSettingAllowed("ShowTaskbarLabels"));
            Assert.False(s.IsSettingAllowed("FileManager"));
            Assert.False(s.IsSettingAllowed("enablemenubar"));
            s.AllowAllSettings = true;
            Assert.True(s.IsSettingAllowed("FileManager"));
        }

        [Fact]
        public void BlockedCommands_CaseInsensitive()
        {
            var s = new McpSettings();
            Assert.True(s.IsCommandBlocked("shutdown"));
            Assert.True(s.IsCommandBlocked("DeleteFile"));
            Assert.False(s.IsCommandBlocked("ToggleSearch"));
        }

        [Fact]
        public void ModesSerializeAsNames()
        {
            var s = new McpSettings();
            s.SetMode(Tool("set_theme", false), ToolMode.Off);
            string json = JsonSerializer.Serialize(s, new JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });
            Assert.Contains("\"set_theme\":\"Off\"", json);
        }
    }
}
