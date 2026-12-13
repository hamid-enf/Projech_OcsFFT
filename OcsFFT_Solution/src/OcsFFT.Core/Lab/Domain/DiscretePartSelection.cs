using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class DiscretePartSelection
    {
        public static DiscreteFamily FamilyOf(PartTemplate template)
        {
            if(template==null||template.IsSource) throw new ArgumentException("Choose a supported discrete R/C/L/diode/LED template.");
            if(template.IsDiode)
                return template.Definition.Value.StartsWith("led.",StringComparison.Ordinal)?DiscreteFamily.Led:DiscreteFamily.Diode;
            if(template.Kind==Solver.ElementKind.Resistor) return DiscreteFamily.Resistor;
            if(template.Kind==Solver.ElementKind.Capacitor) return DiscreteFamily.Capacitor;
            if(template.Kind==Solver.ElementKind.Inductor) return DiscreteFamily.Inductor;
            throw new ArgumentException("Template is not a supported discrete family.");
        }
        public static IReadOnlyList<PartTemplate> Models(DiscreteFamily family,string query="")
        {
            if(!Enum.IsDefined(typeof(DiscreteFamily),family)) throw new ArgumentException("Unknown discrete family.");
            if(query==null) query="";
            if(query.Length>200) throw new ArgumentException("Discrete library query is limited to 200 characters.");
            var result=new List<PartTemplate>();
            foreach(var template in PartLibrary.All)
            {
                if(template.IsSource||FamilyOf(template)!=family) continue;
                var profile=DiscreteLibraryProfiles.Find(template.Definition.Value);
                if(query.Length>0&&!Contains(template.TechnologyName,query)&&!Contains(template.Definition.Value,query)
                    &&!Contains(template.Footprint.PackageId,query)&&!Contains(profile?.Description,query)) continue;
                result.Add(template);
            }
            return result.AsReadOnly();
        }
        private static bool Contains(string text,string query)
        {
            return text!=null&&text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
        }
        public static string Describe(PartTemplate template)
        {
            FamilyOf(template);
            var text=new StringBuilder();
            var profile=DiscreteLibraryProfiles.Find(template.Definition.Value);
            text.AppendLine(template.TechnologyName);
            text.Append("Stable project definition: ").AppendLine(template.Definition.Value);
            text.AppendLine("Ordering-code status: GENERIC. No manufacturer part number is claimed by this definition.");
            if(profile!=null) text.AppendLine(profile.Describe());
            else text.AppendLine("Existing educational library definition. Primary/provenance values and generic package remain unchanged; selecting a technology does not upgrade evidence quality.");
            var f=template.Footprint;
            text.AppendLine();
            text.Append("Package illustration: ").Append(f.PackageId).Append(" / ").AppendLine(f.Style.ToString());
            text.Append("Body L×W×H: ").Append(Mm(f.BodyLengthM)).Append(" × ").Append(Mm(f.BodyWidthM)).Append(" × ").Append(Mm(f.BodyHeightM)).AppendLine(" mm");
            text.Append("Placement pin pitch: ").Append(Mm(f.PinPitchM)).Append(" mm; illustrative lead diameter: ").Append(Mm(f.LeadDiameterM)).AppendLine(" mm");
            text.AppendLine("These are declared generic geometry dimensions, not a manufacturer's toleranced mechanical envelope or guaranteed footprint. The same footprint drives body, leads and insertion checks.");
            if(MagneticAssemblyModel.IsDefinition(template.Definition.Value))
            {
                text.AppendLine(template.NewValue().Magnetic.Describe());
                text.AppendLine("A scalar two-terminal impedance is not a complete multiwinding characteristic. The dedicated editor exposes the full winding matrix without assuming a hidden load.");
            }
            else if(RgbLedModel.IsDefinition(template.Definition.Value))
            {
                text.AppendLine(template.NewValue().Junction.Rgb.Describe());
                text.AppendLine("Independent branch models are compiled from all connected color/common nets, not the first pair of pins.");
            }
            else if(template.IsDiode)
            {
                text.Append("Forward Is: ").Append(N(template.Default.Typ)).AppendLine(" A");
                text.Append("Emission n: ").AppendLine(N(template.DiodeEmission.Typ));
                text.Append("Series Rs: ").Append(N(template.DiodeSeriesResistance?.Typ??0)).AppendLine(" ohm");
                text.AppendLine("Positive current: anode pin 1 to cathode pin 2. Cathode band/flat are orientation cues, not reverse-breakdown or optical simulation.");
                var extension=DiscreteJunctionDefaults.For(template.Definition.Value);
                if(extension==null) text.AppendLine("This template has no reverse-breakdown, optical drive or charge model.");
                else text.AppendLine(extension.Describe());
                text.AppendLine("Recovery and junction capacitance require separate implemented models; no ordering code or family label enables them implicitly.");
            }
            else
            {
                var model=PassiveModel.Estimated(template,template.Definition.Value=="resistor.jumper.ideal");
                text.Append("Default primary: ").Append(N(template.Default.Typ)).Append(' ').AppendLine(template.Unit);
                text.AppendLine("Equivalent topology: series R then series L then primary R/C/L; terminal parallel C/R; capacitor-only series R-C dielectric absorption across primary.");
                foreach(string key in PassiveModel.Keys)
                {
                    var p=model[key];
                    text.Append(key).Append(" = ").Append(N(p.Typ)).Append(' ').Append(p.Unit).Append(" · ").AppendLine(p.Provenance.Source.ToString());
                }
                text.AppendLine("Zero coefficients mean omitted branches in this explicitly limited educational topology, not measured zero parasitics. Estimated parameters are not manufacturer-calibrated.");
                text.AppendLine("Polarity/damage, power/voltage/current limits, nonlinear bias/saturation and thermal behavior are not inferred solely from a body style. Existing explicit model controls remain separate.");
            }
            text.AppendLine();
            text.AppendLine("Selecting a model returns the existing explicitly supported terminal topology to the normal placement transaction. It does not create a project component until placement succeeds. Cancel does not alter the graph, value map, physical seats, accepted history or source settings.");
            return text.ToString();
        }
        private static string Mm(double metres)
        {
            return (metres*1000).ToString("G9",CultureInfo.InvariantCulture);
        }
        private static string N(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
