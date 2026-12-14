using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PowerStageConstructionReport
    {
        public static string Describe(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independent discrete-stage construction / "+document.Id+"\n");
            text.AppendLine("This is an editable component/node assembly, NOT a converter IC or module manufacturer profile. Package geometry and terminal IDs remain independent of electrical law.");
            foreach(var part in document.Components)
            {
                text.AppendLine(part.Id+" / "+part.FamilyName+" | "+string.Join(", ",part.PinIds.Select(pin=>pin+"→"+part.Node(pin))));
                if(part.Primitive.HasValue)
                {
                    text.AppendLine("  original "+part.Value.Name+"="+N(part.Value.Typ)+" "+part.Value.Unit+" | "+part.Value.Provenance);
                    if(part.Primitive==AssemblyPrimitive.Inductor||part.Primitive==AssemblyPrimitive.VoltageDriver)
                        text.AppendLine("  separately retained series resistance="+N(part.SeriesOhms)+" ohm");
                    if(part.Primitive==AssemblyPrimitive.VoltageDriver)
                        text.AppendLine("  source timeline edges="+(part.Drive.Timeline?.Edges.Count??0)+"; explicit source/ramp attribution="+part.Drive.Evidence);
                }
                if(part.Analog?.GeneralIc!=null)
                {
                    text.AppendLine("  independent body="+part.Analog.Package.Id+"; body attribution="+part.Analog.Package.Evidence);
                    text.AppendLine("  "+part.Analog.GeneralIc.Describe());
                    foreach(var p in part.Analog.GeneralIc.Inputs.Export())
                        text.AppendLine("  "+p.Name+"="+N(p.Typ)+" "+p.Unit+" | "+p.Provenance);
                }
                if(part.Analog?.Transformer!=null)
                {
                    text.AppendLine("  explicit dot/winding/geometry/linear field matrix; no hysteresis, saturation continuation or certified barrier");
                    foreach(var rule in TransformerConstruction.Rules(part.Analog.Transformer.WindingCount))
                    {
                        var p=part.Analog.Transformer.Parameter(rule.Key);
                        text.AppendLine("  "+p.Name+"="+N(p.Typ)+" "+p.Unit+" | "+p.Provenance);
                    }
                }
            }
            text.AppendLine("Known unavailable: original manufacturer commercial PN/revision/page/min-typ-max/lifecycle qualification, certified CAD/pinout, gate charge/driver bootstrap, body diode/avalanche, reverse recovery, nonlinear core saturation, automatic current limiting, compensated loop stability and offline shock/fire/isolation qualification.");
            text.AppendLine("A common-return flyback is NOT galvanically isolated. Power macro pin leakage/capacitance to VSS is explicit. Rendered lead spacing is not certified creepage/clearance. An offline/high-voltage label cannot turn these low-voltage educational stages into safe mains equipment.");
            return text.ToString();
        }
        public static string Csv(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => InstrumentationComplexSystem.Quote(value??"");
            var text=new StringBuilder("component,inventory,key,unit,selected,source,reference,page,revision\n");
            void Row(AssemblyComponent part,string inventory,ParameterSpec p)
                => text.AppendLine(string.Join(",",Q(part.Id),inventory,Q(p.Name),Q(p.Unit),N(p.Typ),p.Provenance.Source,Q(p.Provenance.Reference),Q(p.Provenance.PageOrFigure),Q(p.Provenance.Revision)));
            foreach(var part in document.Components)
            {
                foreach(string pin in part.PinIds)
                    text.AppendLine(string.Join(",",Q(part.Id),"actual-node",Q(pin),"",Q(part.Node(pin)),"","","",""));
                if(part.Primitive.HasValue) Row(part,"primitive",part.Value);
                if(part.Analog?.GeneralIc!=null)
                    foreach(var p in part.Analog.GeneralIc.Inputs.Export()) Row(part,"independent-ic-law",p);
                if(part.Analog?.Transformer!=null)
                    foreach(var rule in TransformerConstruction.Rules(part.Analog.Transformer.WindingCount)) Row(part,"independent-transformer",part.Analog.Transformer.Parameter(rule.Key));
                if(part.Primitive==AssemblyPrimitive.Inductor||part.Primitive==AssemblyPrimitive.VoltageDriver)
                    text.AppendLine(string.Join(",",Q(part.Id),"separate-series-path","seriesOhms","ohm",N(part.SeriesOhms),SourceKind.UserDefined,Q("Explicit actual primitive series path, not manufacturer calibrated"),"",""));
                if(part.Analog!=null)
                {
                    var package=part.Analog.Package;
                    foreach(var dimension in new[] {("length",package.Length),("width",package.Width),("height",package.Height)})
                        text.AppendLine(string.Join(",",Q(part.Id),"independent-geometry",dimension.Item1,"m",N(dimension.Item2),package.Evidence.Source,Q(package.Evidence.Reference),Q(package.Evidence.PageOrFigure),Q(package.Evidence.Revision)));
                }
            }
            return text.ToString();
        }
    }
}
