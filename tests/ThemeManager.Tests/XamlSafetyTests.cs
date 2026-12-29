using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CairoDesktop.ThemeManager;
using Xunit;

namespace ThemeManager.Tests
{
    public class XamlSafetyTests
    {
        private static string Check(string content) => XamlSafety.Check(new MemoryStream(Encoding.UTF8.GetBytes(
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:s=\"clr-namespace:System;assembly=mscorlib\">" +
            content + "</ResourceDictionary>")));

        public static IEnumerable<object[]> CairoThemes() =>
            Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "CairoThemes"), "*.xaml").Select(f => new object[] { Path.GetFileName(f) });

        [Theory]
        [MemberData(nameof(CairoThemes))]
        public void AcceptsCairosOwnThemes(string name)
        {
            using (FileStream theme = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "CairoThemes", name)))
                Assert.Null(XamlSafety.Check(theme));
        }

        [Theory]
        [InlineData("<SolidColorBrush x:Key=\"A\" Color=\"#FF112233\" />")]
        [InlineData("<s:Double x:Key=\"Size\">12</s:Double>")]
        [InlineData("<Image x:Key=\"A\" Source=\"..\\Resources\\logo.png\" />")]
        [InlineData("<Style x:Key=\"A\" TargetType=\"{x:Type Button}\"><Setter Property=\"Tag\" Value=\"{x:Static s:String.Empty}\" /></Style>")]
        public void AcceptsWhatThemesUse(string content) => Assert.Null(Check(content));

        [Theory]
        [InlineData("<ObjectDataProvider x:Key=\"A\" />", "ObjectDataProvider")]
        [InlineData("<s:Object x:Key=\"A\" x:FactoryMethod=\"s:Activator.CreateInstance\" />", "FactoryMethod")]
        [InlineData("<s:Object x:Key=\"A\"><x:FactoryMethod>Exit</x:FactoryMethod></s:Object>", "FactoryMethod")]
        [InlineData("<s:Object x:Key=\"A\"><x:Arguments><s:Int32>1</s:Int32></x:Arguments></s:Object>", "Arguments")]
        [InlineData("<s:Object xmlns:y=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:Key=\"A\" y:FactoryMethod=\"Exit\" />", "FactoryMethod")]
        [InlineData("<Button x:Key=\"A\" Tag=\"{s:Object x:FactoryMethod=Exit}\" />", "FactoryMethod")]
        [InlineData("<Button x:Key=\"A\" Tag=\" { ObjectDataProvider MethodName=Start}\" />", "ObjectDataProvider")]
        [InlineData("<x:Code>void F() {}</x:Code>", "Code")]
        [InlineData("<ResourceDictionary x:Key=\"A\" Source=\"https://example.com/a.xaml\" />", "another ResourceDictionary")]
        [InlineData("<ResourceDictionary x:Key=\"A\"><ResourceDictionary.Source>a.xaml</ResourceDictionary.Source></ResourceDictionary>", "another ResourceDictionary")]
        [InlineData("<Frame x:Key=\"A\" Source=\"https://example.com/a.xaml\" />", "Frame")]
        [InlineData("<d:Process xmlns:d=\"clr-namespace:System.Diagnostics;assembly=System\" x:Key=\"A\" />", "code namespace")]
        [InlineData("<d:Process xmlns:d=\" clr-namespace:System.Diagnostics;assembly=System\" x:Key=\"A\" />", "code namespace")]
        public void RejectsCode(string content, string reason) => Assert.Contains(reason, Check(content));
    }
}
