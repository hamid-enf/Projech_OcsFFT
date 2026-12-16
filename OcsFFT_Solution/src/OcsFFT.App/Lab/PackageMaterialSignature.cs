using System;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Markup;
using System.Windows.Media.Media3D;
using System.Xml;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>
    /// Evidence signature for the actual exterior material, including nested
    /// finish layers, opacity, screen drawings and polarity-label brushes.
    /// Merely checking Material != null misses a missing label, changed LED
    /// colour, mirrored texture or a front finish replaced by the back finish.
    /// </summary>
    internal static class PackageMaterialSignature
    {
        private sealed class Signature
        {
            internal readonly string Value;
            internal Signature(string value) { Value=value; }
        }
        private static readonly ConditionalWeakTable<Material,Signature> Frozen=
            new ConditionalWeakTable<Material,Signature>();
        internal static string Of(Material material)
        {
            if(material==null) return "NO_MATERIAL";
            // Only a frozen Freezable may be cached. A live brush can change
            // while preserving reference identity; do not hide that mutation.
            if(material.IsFrozen) return Frozen.GetValue(material,Create).Value;
            return Create(material).Value;
        }
        private static Signature Create(Material material)
        {
            string markup;
            var text=new StringBuilder();
            var settings=new XmlWriterSettings {
                OmitXmlDeclaration=true,Indent=false,NewLineHandling=NewLineHandling.None,
                CheckCharacters=true,ConformanceLevel=ConformanceLevel.Fragment
            };
            using(var output=new StringWriter(text,CultureInfo.InvariantCulture))
            using(var writer=XmlWriter.Create(output,settings))
            {
                // WPF serializes the actual brush/drawing resource graph. No
                // disk/network resources are resolved by this read-only save.
                // Unsupported custom materials fail evidence generation rather
                // than being silently collapsed to a generic "has finish" tag.
                XamlWriter.Save(material,writer);
                writer.Flush();
                markup=text.ToString();
            }
            if(string.IsNullOrWhiteSpace(markup))
                throw new InvalidOperationException("Actual exterior material could not be described for evidence.");
            return new Signature(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(markup))));
        }
    }
}
