using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CairoDesktop.ThemeManager
{
    /// <summary>
    /// Cairo loads theme XAML with XamlReader, which can instantiate arbitrary .NET types.
    /// This is a best-effort screen, not a sandbox: only install repos you trust.
    /// </summary>
    internal static class XamlSafety
    {
        private static readonly string[] PresentationNamespaces =
        {
            "http://schemas.microsoft.com/winfx/2006/xaml/presentation",
            "http://schemas.microsoft.com/netfx/2007/xaml/presentation",
            "http://schemas.microsoft.com/netfx/2009/xaml/presentation",
        };

        private static readonly string[] BlockedElements =
        {
            "ObjectDataProvider", "Code", "XmlDataProvider", "FrameworkElementFactory",
            // These load other pages or XAML, which would not be checked.
            "Frame", "NavigationWindow", "WebBrowser"
        };

        // x: directives that call a method, or a constructor with arguments, or that attach code. No theme needs them.
        private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";
        private static readonly string[] BlockedDirectives =
        {
            "FactoryMethod", "Arguments", "TypeArguments", "Code", "Class", "Subclass"
        };

        // The same things written as {markup extensions}.
        private static readonly Regex BlockedInMarkupExtension = new Regex(
            @"\b(FactoryMethod|TypeArguments|ObjectDataProvider|XmlDataProvider|FrameworkElementFactory)\b|:Arguments\b");

        /// <summary>Returns null if acceptable, otherwise the reason it was rejected.</summary>
        public static string Check(Stream xaml)
        {
            XDocument doc;
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                using (var reader = XmlReader.Create(xaml, settings))
                    doc = XDocument.Load(reader);
            }
            catch (Exception ex)
            {
                return "not valid XML (" + ex.Message + ")";
            }

            XElement root = doc.Root;
            if (root == null || root.Name.LocalName != "ResourceDictionary" || !PresentationNamespaces.Contains(root.Name.NamespaceName))
                return "root is not a WPF ResourceDictionary";

            foreach (XElement el in doc.Descendants())
            {
                if (BlockedElements.Contains(el.Name.LocalName))
                    return $"contains <{el.Name.LocalName}>";
                if (IsBlockedDirective(el.Name))
                    return $"contains x:{el.Name.LocalName}";
                if (el.Name.LocalName == "ResourceDictionary.Source")
                    return "loads another ResourceDictionary";
            }

            foreach (XAttribute attribute in doc.Descendants().Attributes())
            {
                string v = attribute.Value;
                if (attribute.IsNamespaceDeclaration)
                {
                    if (v.IndexOf("clr-namespace:", StringComparison.OrdinalIgnoreCase) >= 0 && !IsAllowedClrNamespace(v))
                        return $"references code namespace '{v}'";
                    continue;
                }

                if (IsBlockedDirective(attribute.Name))
                    return $"contains x:{attribute.Name.LocalName}";

                Match blocked = v.TrimStart().StartsWith("{", StringComparison.Ordinal) ? BlockedInMarkupExtension.Match(v) : Match.Empty;
                if (blocked.Success)
                    return $"contains {blocked.Value.TrimStart(':')} in a markup extension";

                // The other dictionary would be loaded without having been checked.
                if (attribute.Name.LocalName == "Source" && attribute.Parent.Name.LocalName == "ResourceDictionary")
                    return $"loads another ResourceDictionary ('{v}')";
            }

            return null;
        }

        private static bool IsBlockedDirective(XName name) =>
            name.NamespaceName == XamlNamespace && BlockedDirectives.Contains(name.LocalName);

        // Themes legitimately reference Cairo's own types (e.g. WindowsThemeColorManager) and System primitives.
        private static bool IsAllowedClrNamespace(string v)
        {
            string lower = v.ToLowerInvariant();
            if (lower.Contains("system.diagnostics") || lower.Contains("system.io") || lower.Contains("system.reflection"))
                return false;
            return lower.StartsWith("clr-namespace:cairodesktop")
                || lower.StartsWith("clr-namespace:managedshell")
                || lower.StartsWith("clr-namespace:system;")
                || lower == "clr-namespace:system";
        }
    }
}
