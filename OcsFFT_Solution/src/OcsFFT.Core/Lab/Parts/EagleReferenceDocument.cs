using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class EagleReferenceChoice
    {
        public string DeviceSet { get; }
        public string Device { get; }
        public string Package { get; }
        public int ConnectionCount { get; }
        internal EagleReferenceChoice(string set,string device,string package,int connections)
        {
            DeviceSet=set;
            Device=device;
            Package=package;
            ConnectionCount=connections;
        }
        public override string ToString()
        {
            return DeviceSet+" / "+(Device.Length==0?"<empty device suffix>":Device)+" / "+Package+" · "+ConnectionCount+" source connections";
        }
    }

    /// <summary>Local bounded native CAD inspection, never an executable file,
    /// external DTD resolver, source URL fetch or inferred manufacturer model.</summary>
    public sealed partial class EagleReferenceDocument
    {
        public const int MaximumBytes=2*1024*1024;
        private readonly XElement _library;
        public string SourceSha256 { get; }
        public IReadOnlyList<EagleReferenceChoice> Choices { get; }
        private EagleReferenceDocument(XElement library,string hash,List<EagleReferenceChoice> choices)
        {
            _library=library;
            SourceSha256=hash;
            Choices=Array.AsReadOnly(choices.ToArray());
        }
        public static EagleReferenceDocument Parse(byte[] bytes)
        {
            if(bytes==null||bytes.Length==0||bytes.Length>MaximumBytes) throw new ArgumentException("Native reference file must be nonempty and at most 2 MiB.");
            string text=new UTF8Encoding(false,true).GetString(bytes);
            if(text.Length>0&&text[0]=='\ufeff') text=text.Substring(1);
            var settings=new XmlReaderSettings
            {
                DtdProcessing=DtdProcessing.Ignore,XmlResolver=null,
                MaxCharactersInDocument=MaximumBytes,MaxCharactersFromEntities=1,
                IgnoreComments=true,IgnoreProcessingInstructions=true
            };
            XDocument document;
            using(var reader=XmlReader.Create(new StringReader(text),settings)) document=XDocument.Load(reader,LoadOptions.None);
            if(document.Root==null||document.Root.Name!="eagle") throw new ArgumentException("Only a native unnamespaced EAGLE XML library is supported; binary CAD and arbitrary XML are not guessed.");
            int count=0;
            foreach(var element in document.Descendants())
            {
                if(element.Name.NamespaceName.Length!=0) throw new ArgumentException("Namespaced native elements are not silently treated as ordinary EAGLE geometry.");
                if(++count>30000) throw new ArgumentException("Native CAD element budget exceeded.");
                int depth=0;
                foreach(var ancestor in element.Ancestors()) if(++depth>32) throw new ArgumentException("Native CAD nesting exceeds the inspection budget.");
            }
            var drawing=One(document.Root,"drawing");
            var library=One(drawing,"library");
            One(library,"packages"); One(library,"symbols");
            var choices=new List<EagleReferenceChoice>();
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var set in One(library,"devicesets").Elements("deviceset"))
            {
                string setName=Required(set,"name");
                foreach(var device in One(set,"devices").Elements("device"))
                {
                    string name=(string)device.Attribute("name")??"";
                    string package=(string)device.Attribute("package");
                    if(string.IsNullOrWhiteSpace(package)) continue;
                    string key=setName+"|"+name;
                    if(!keys.Add(key)) throw new ArgumentException("Ambiguous duplicate native deviceset/device identity.");
                    int connections=0;
                    foreach(var connection in One(device,"connects").Elements("connect")) connections++;
                    choices.Add(new EagleReferenceChoice(setName,name,package,connections));
                    if(choices.Count>512) throw new ArgumentException("Native library contains more than 512 selectable devices; supply a smaller curated source.");
                }
            }
            if(choices.Count==0) throw new ArgumentException("No explicit packaged devices with connection maps were found.");
            string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            return new EagleReferenceDocument(new XElement(library),hash,choices);
        }
        private static XElement One(XElement parent,string name)
        {
            XElement found=null;
            foreach(var child in parent.Elements(name))
            {
                if(found!=null) throw new ArgumentException("Duplicate native CAD container: "+name);
                found=child;
            }
            return found??throw new ArgumentException("Native CAD container missing: "+name);
        }
        private static XElement Named(XElement parent,string kind,string name)
        {
            XElement found=null;
            foreach(var element in parent.Elements(kind))
                if((string)element.Attribute("name")==name)
                {
                    if(found!=null) throw new ArgumentException("Duplicate native CAD named object: "+kind+" "+name);
                    found=element;
                }
            return found??throw new ArgumentException("Missing native CAD named object: "+kind+" "+name);
        }
        private static string Required(XElement element,string name)
        {
            string value=(string)element.Attribute(name);
            if(string.IsNullOrWhiteSpace(value)||value.Length>200||value.IndexOf('|')>=0) throw new ArgumentException("Missing, ambiguous or unbounded native CAD identifier: "+name);
            foreach(char c in value) if(char.IsControl(c)) throw new ArgumentException("Native CAD identifier contains a control character.");
            return value;
        }
        private static double Coordinate(XElement element,string name)
        {
            string text=(string)element.Attribute(name);
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)||Math.Abs(value)>10000)
                throw new ArgumentException("Native CAD numeric field requires finite explicit millimetres: "+name);
            return value;
        }
        private static int Rotation(XElement element,bool allowCardinal)
        {
            string value=(string)element.Attribute("rot")??"R0";
            if(value=="R0") return 0;
            if(allowCardinal&&(value=="R90"||value=="R180"||value=="R270")) return int.Parse(value.Substring(1),CultureInfo.InvariantCulture);
            throw new ArgumentException("Mirrored, spun or unsupported rotated native geometry is refused: "+value);
        }
    }
}
