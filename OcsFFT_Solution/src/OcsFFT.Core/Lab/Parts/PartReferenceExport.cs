using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public static class PartReferenceExport
    {
        public static IReadOnlyDictionary<string,string> Create(PartNumberReference part,string selectedPad=null,string measurementFirstPad=null)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            if(selectedPad!=null&&part.Pad(selectedPad)==null) throw new ArgumentException("Selected pad is absent from this exact package.");
            if(measurementFirstPad!=null&&part.Pad(measurementFirstPad)==null) throw new ArgumentException("First measurement pad is absent from this exact package.");
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal)
            {
                ["reference-review.txt"]=new PartReferenceInspection(part).ToText(),
                ["reference-manifest.json"]=Manifest(part),
                ["reference-release-state.json"]=JsonSerializer.Serialize(new
                {
                    part.IdentityKey,
                    part.CanPlaceInSolver,
                    part.ManufacturerIdentityVerified,
                    part.ManufacturerElectricalDataVerified,
                    part.ManufacturerMechanicalEnvelopeVerified,
                    part.BodyHeightMm,
                    evidenceKind=part.Source.Kind.ToString(),
                    pcbLandsArePhysicalLeads=false,
                    electricalModelBinding=(string)null,
                    ownerAcceptanceRecorded=false
                },new JsonSerializerOptions {WriteIndented=true}),
                ["exact-pad-map.csv"]=PadCsv(part),
                ["source-pad-row-inspection.txt"]=PartCadRowReport.Create(part),
                ["package-cad-top.svg"]=new PartReferenceGraphic(part,false).Svg(selectedPad,measurementFirstPad),
                ["schematic-pin-map.svg"]=new PartReferenceGraphic(part,true).Svg(selectedPad,measurementFirstPad),
                ["ATTRIBUTION.txt"]=part.Source.Publisher+"\n"+part.Source.Url+"\n"+part.Source.License+"\n"+part.Source.LicenseUrl
                    +"\nAdaptation: selected source CAD coordinates, pad map and symbol geometry. Original text/polygons/styles are not fully reproduced. No manufacturer endorsement is implied.\n",
                ["README.txt"]="PART-NUMBER REFERENCE ONLY\nThis is not a placeable simulation component, manufacturer-verified datasheet extraction, physical 3D package, calibration or owner acceptance result. Pin map and CAD geometry identify one exact source device/package; family names and other package suffixes are not substituted.\nThe manifest preserves the source locator, revision, source-byte digest and attribution. The digest is a recorded identity of retrieved CAD bytes, not an authenticity signature. Primary manufacturer electrical and mechanical evidence is still required.\nSVG coordinates reconstruct source PCB lands/artwork and symbol pin endpoints, not a photograph or internal transistor schematic. Unknown physical body height remains null/unavailable, not zero or a guessed extrusion. Source links are text; opening/exporting this card does not fetch them.\nCSV string columns are literal quoted text; import as text if using spreadsheet software. The JSON manifest can be parsed as a reference catalog, but this never installs a solver model or enables placement.\n"
            };
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
        }
        public static string Manifest(PartNumberReference part)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            var pads=new List<object>();
            foreach(var p in part.Pads) pads.Add(new {number=p.Number,xMm=p.Xmm,yMm=p.Ymm,widthMm=p.WidthMm,heightMm=p.HeightMm,rotationDegrees=0});
            var connections=new List<object>();
            foreach(var c in part.Connections) connections.Add(new {pad=c.Pad,gate=c.Gate,signal=c.Signal});
            var circles=new List<object>();
            foreach(var c in part.PackageCircles) circles.Add(new {xMm=c.Xmm,yMm=c.Ymm,radiusMm=c.RadiusMm,widthMm=c.WidthMm,layer=c.Layer});
            var gates=new List<object>();
            foreach(var g in part.Gates)
            {
                var pins=new List<object>();
                foreach(var p in g.Pins) pins.Add(new {signal=p.Signal,xMm=p.Xmm,yMm=p.Ymm,rotationDegrees=p.RotationDegrees});
                gates.Add(new {name=g.Name,symbol=g.Symbol,xMm=g.Xmm,yMm=g.Ymm,lines=Lines(g.Lines),pins});
            }
            var s=part.Source;
            return JsonSerializer.Serialize(new
            {
                schemaVersion=1,
                sources=new[] {new {id=s.Id,publisher=s.Publisher,kind=s.Kind.ToString(),url=s.Url,revision=s.Revision,
                    sha256=s.Sha256,license=s.License,licenseUrl=s.LicenseUrl,retrievedUtc=s.RetrievedUtc}},
                entries=new[] {new
                {
                    manufacturer=part.Manufacturer,partNumber=part.PartNumber,family=part.Family,package=part.Package,
                    sourceId=s.Id,sourceLocator=part.SourceLocator,identityBasis=part.IdentityBasis,notes=part.Notes,
                    pads,connections,packageLines=Lines(part.PackageLines),packageCircles=circles,gates
                }}
            },new JsonSerializerOptions {WriteIndented=true});
        }
        private static List<object> Lines(IReadOnlyList<PartCadLine> lines)
        {
            var result=new List<object>();
            foreach(var l in lines) result.Add(new {x1Mm=l.X1mm,y1Mm=l.Y1mm,x2Mm=l.X2mm,y2Mm=l.Y2mm,widthMm=l.WidthMm,layer=l.Layer});
            return result;
        }
        private static string PadCsv(PartNumberReference part)
        {
            var text=new StringBuilder("manufacturer,exact_part_number,package,pad,gate,signal,x_mm,y_mm,pcb_land_width_mm,pcb_land_height_mm,source_id\n");
            foreach(var p in part.Pads)
            {
                var c=part.ConnectionAt(p.Number);
                text.Append(Cell(part.Manufacturer)).Append(',').Append(Cell(part.PartNumber)).Append(',').Append(Cell(part.Package)).Append(',');
                text.Append(Cell(p.Number)).Append(',').Append(Cell(c.Gate)).Append(',').Append(Cell(c.Signal)).Append(',');
                text.Append(N(p.Xmm)).Append(',').Append(N(p.Ymm)).Append(',').Append(N(p.WidthMm)).Append(',').Append(N(p.HeightMm)).Append(',');
                text.Append(Cell(part.Source.Id)).Append('\n');
            }
            return text.ToString();
        }
        private static string Cell(string value) { return "\""+(value??"").Replace("\"","\"\"")+"\""; }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
