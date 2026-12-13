using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed partial class EagleReferenceDocument
    {
        public EagleReferenceImport Extract(EagleReferenceImportRequest request)
        {
            if(request==null) throw new ArgumentNullException(nameof(request));
            if(string.IsNullOrWhiteSpace(request.IdentityEvidence)||request.IdentityEvidence.Length>350)
                throw new ArgumentException("Explicit bounded identity/source evidence is required; a family name alone cannot supply an ordering code.");
            EagleReferenceChoice selected=null;
            foreach(var choice in Choices)
                if(choice.DeviceSet==request.DeviceSet&&choice.Device==request.Device) { selected=choice; break; }
            if(selected==null) throw new ArgumentException("Choose an exact native deviceset/device pair from this file; no family/package guess is performed.");
            var set=Named(One(_library,"devicesets"),"deviceset",selected.DeviceSet);
            var device=Named(One(set,"devices"),"device",selected.Device);
            var package=Named(One(_library,"packages"),"package",selected.Package);
            var omissions=new List<string>();
            var pads=new List<PartCadPad>();
            var lines=new List<PartCadLine>();
            var circles=new List<PartCadCircle>();
            var omittedPackage=new SortedDictionary<string,int>(StringComparer.Ordinal);
            foreach(var item in package.Elements())
            {
                switch(item.Name.LocalName)
                {
                    case "smd":
                        Rotation(item,false);
                        if((string)item.Attribute("roundness") is string roundness&&roundness!="0")
                            throw new ArgumentException("Rounded native lands are outside the exact rectangular-land reference format.");
                        if(Layer(item)!=1) throw new ArgumentException("Only explicit top copper SMD lands are supported; bottom/mirrored packages are not transformed by guess.");
                        pads.Add(new PartCadPad(Required(item,"name"),Coordinate(item,"x"),Coordinate(item,"y"),Coordinate(item,"dx"),Coordinate(item,"dy")));
                        break;
                    case "wire": lines.Add(ReadLine(item)); break;
                    case "circle": circles.Add(new PartCadCircle(Coordinate(item,"x"),Coordinate(item,"y"),Coordinate(item,"radius"),Coordinate(item,"width"),Layer(item))); break;
                    case "pad": throw new ArgumentException("Through-hole native pads need explicit drill/shape support; they cannot be replaced by SMD rectangles.");
                    case "description": break;
                    case "text": case "rectangle": case "polygon": case "hole":
                        string kind=item.Name.LocalName;
                        omittedPackage.TryGetValue(kind,out int count);
                        omittedPackage[kind]=count+1;
                        break;
                    default: throw new ArgumentException("Unsupported native package construct cannot be silently ignored: "+item.Name.LocalName);
                }
                if(pads.Count>256||lines.Count>1024||circles.Count>256) throw new ArgumentException("Selected native package exceeds the bounded preview inventory.");
            }
            foreach(var omission in omittedPackage) omissions.Add("Package "+omission.Key+": "+omission.Value+" source elements omitted; these are not reconstructed in the preview.");
            var connections=new List<PartCadConnection>();
            foreach(var c in One(device,"connects").Elements("connect"))
            {
                string pad=Required(c,"pad");
                if(pad.IndexOf(' ')>=0) throw new ArgumentException("Native multi-pad signal mapping requires a richer reference schema; no pad is chosen arbitrarily.");
                connections.Add(new PartCadConnection(pad,Required(c,"gate"),Required(c,"pin")));
                if(connections.Count>256) throw new ArgumentException("Too many selected native pin mappings.");
            }
            var gates=new List<PartCadGate>();
            foreach(var gate in One(set,"gates").Elements("gate"))
            {
                Rotation(gate,false);
                string symbolName=Required(gate,"symbol");
                var symbol=Named(One(_library,"symbols"),"symbol",symbolName);
                var gateLines=new List<PartCadLine>();
                var pins=new List<PartCadSymbolPin>();
                int omittedText=0;
                foreach(var item in symbol.Elements())
                {
                    switch(item.Name.LocalName)
                    {
                        case "wire": gateLines.Add(ReadLine(item)); break;
                        case "pin": pins.Add(new PartCadSymbolPin(Required(item,"name"),Coordinate(item,"x"),Coordinate(item,"y"),Rotation(item,true))); break;
                        case "text": omittedText++; break;
                        case "description": break;
                        default: throw new ArgumentException("Unsupported native symbol geometry is not approximated: "+item.Name.LocalName);
                    }
                    if(gateLines.Count>1024||pins.Count>256) throw new ArgumentException("Selected native symbol exceeds the preview budget.");
                }
                if(omittedText>0) omissions.Add("Gate "+Required(gate,"name")+": "+omittedText+" source text elements omitted; pin endpoints receive generated source-map labels.");
                gates.Add(new PartCadGate(Required(gate,"name"),symbolName,Coordinate(gate,"x"),Coordinate(gate,"y"),gateLines,pins));
                if(gates.Count>64) throw new ArgumentException("Too many native symbol gates.");
            }
            omissions.Add("Pin lead-length style, variable text and internal electrical circuitry are not inferred. Coordinates are CAD millimetres, not a manufacturer physical envelope.");
            string notes=string.Join(" ",omissions);
            if(notes.Length>2400) throw new ArgumentException("Selected source has too many omissions for an honest bounded reference card.");
            var source=new PartEvidenceSource("local-eagle-"+SourceSha256,request.Publisher,PartEvidenceKind.SecondaryCadLibrary,
                request.SourceUrl,request.Revision,SourceSha256,request.License,request.LicenseUrl,request.RetrievedUtc);
            var part=new PartNumberReference(request.Manufacturer,request.PartNumber,selected.DeviceSet,selected.Package,source,
                "Native deviceset "+selected.DeviceSet+" / device '"+selected.Device+"' / package "+selected.Package,
                "Owner-supplied complete ordering identity, not independently verified: "+request.IdentityEvidence,
                notes,pads,connections,lines,circles,gates);
            // Reuse the strict reference-format validator before anything can
            // enter a browser/session. Native parsing alone is not acceptance.
            var validated=PartNumberCatalog.Parse(PartReferenceExport.Manifest(part));
            new PartReferenceGraphic(validated.Entries[0],false);
            new PartReferenceGraphic(validated.Entries[0],true);
            return new EagleReferenceImport(validated,omissions,SourceSha256);
        }
        private static PartCadLine ReadLine(XElement item)
        {
            string curve=(string)item.Attribute("curve");
            if(curve!=null&&(!double.TryParse(curve,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||value!=0))
                throw new ArgumentException("Curved native wires cannot be replaced by straight chords.");
            return new PartCadLine(Coordinate(item,"x1"),Coordinate(item,"y1"),Coordinate(item,"x2"),Coordinate(item,"y2"),Coordinate(item,"width"),Layer(item));
        }
        private static int Layer(XElement item)
        {
            if(!int.TryParse((string)item.Attribute("layer"),NumberStyles.None,CultureInfo.InvariantCulture,out int layer)||layer<1||layer>255)
                throw new ArgumentException("Native geometry needs an explicit supported CAD layer.");
            return layer;
        }
    }
}
