using System;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Markup;
using System.Windows.Media;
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
        private static string Simple(Material material)
        {
            if(material.HasAnimatedProperties) return null;
            if(material is MaterialGroup group)
            {
                var text=new StringBuilder("group[");
                foreach(var child in group.Children)
                {
                    string signature=Of(child);
                    text.Append(signature.Length).Append(':').Append(signature);
                }
                return text.Append(']').ToString();
            }
            System.Windows.Media.Brush brush;
            string prefix;
            if(material is DiffuseMaterial diffuse)
            {
                brush=diffuse.Brush;
                prefix="diffuse/"+diffuse.Color.ToString(CultureInfo.InvariantCulture)+"/"+
                    diffuse.AmbientColor.ToString(CultureInfo.InvariantCulture);
            }
            else if(material is EmissiveMaterial emissive)
            {
                brush=emissive.Brush;
                prefix="emissive/"+emissive.Color.ToString(CultureInfo.InvariantCulture);
            }
            else if(material is SpecularMaterial specular)
            {
                brush=specular.Brush;
                prefix="specular/"+specular.Color.ToString(CultureInfo.InvariantCulture)+"/"+
                    specular.SpecularPower.ToString("R",CultureInfo.InvariantCulture);
            }
            else return null;
            if(brush==null) return prefix+"/no-brush";
            if(!(brush is SolidColorBrush solid)||brush.HasAnimatedProperties) return null;
            return prefix+"/"+solid.Color.ToString(CultureInfo.InvariantCulture)+"/"+
                solid.Opacity.ToString("R",CultureInfo.InvariantCulture)+"/"+
                solid.Transform.Value.ToString(CultureInfo.InvariantCulture)+"/"+
                solid.RelativeTransform.Value.ToString(CultureInfo.InvariantCulture);
        }

        private static Signature Create(Material material)
        {
            // Most package meshes use simple painted/metallic finishes. Do
            // not construct an XML writer and a WPF serializer for each such
            // mesh at every heading. Preserve every visible scalar explicitly.
            string fast=Simple(material);
            if(fast!=null) return new Signature(fast);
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
