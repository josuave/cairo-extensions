using System;
using System.IO;
using System.Linq;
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
            "ObjectDataProvider", "Code", "XmlDataProvider", "FrameworkElementFactory"
        };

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
            }

            foreach (XAttribute ns in doc.Descendants().Attributes().Where(a => a.IsNamespaceDeclaration))
            {
                string v = ns.Value;
                if (v.StartsWith("clr-namespace:", StringComparison.OrdinalIgnoreCase) && !IsAllowedClrNamespace(v))
                    return $"references code namespace '{v}'";
            }

            return null;
        }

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
