using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcLeadProjection
    {
        public string Pin { get; }
        public double Length { get; }
        public double Area { get; }
        public double Ohms { get; }
        public double ThermalConductance { get; }
        public double? ActualAmps { get; }
        public double? HypotheticalLeadWatts => ActualAmps.HasValue?ActualAmps.Value*ActualAmps.Value*Ohms:(double?)null;
        internal IcLeadProjection(AssemblyAnalogPin pin,double resistivity,double conductivity,double? amps)
        {
            Pin=pin.Id;
            double dx=pin.End.X-pin.Anchor.X,dy=pin.End.Y-pin.Anchor.Y,dz=pin.End.Z-pin.Anchor.Z;
            Length=Math.Sqrt(dx*dx+dy*dy+dz*dz);
            Area=Math.PI*pin.Radius*pin.Radius;
            Ohms=resistivity*Length/Area;
            ThermalConductance=conductivity*Area/Length;
            ActualAmps=amps;
        }
    }
    public sealed class IcLeadMaterialProjection
    {
        public IReadOnlyList<IcLeadProjection> Leads { get; }
        public Provenance MaterialEvidence { get; }
        public double Resistivity { get; }
        public double Conductivity { get; }
        public IcLeadMaterialProjection(AssemblyComponent part,double resistivity,double conductivity,Provenance evidence,IcCircuitGraph endpoint=null)
        {
            if(part?.Analog==null||!double.IsFinite(resistivity)||!double.IsFinite(conductivity)||resistivity<=0||resistivity>1||conductivity<=0||conductivity>1e5||evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference)) throw new ArgumentException("Explicit bounded user-attributed bulk material assumptions required; material names are not numerical properties.");
            if(endpoint!=null&&endpoint.Component!=part.Id) throw new ArgumentException("Actual current origin must match selected component.");
            Resistivity=resistivity;
            Conductivity=conductivity;
            MaterialEvidence=evidence;
            Leads=Array.AsReadOnly(part.Analog.Package.Pins.Select(p=>new IcLeadProjection(p,resistivity,conductivity,endpoint==null?(double?)null:endpoint.ActualAmps[p.Id])).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("SEPARATE lead-material projection, not installed series elements\n");
            text.AppendLine("Explicit resistivity "+N(Resistivity)+" ohm*m; thermal conductivity "+N(Conductivity)+" W/(m*K) | "+MaterialEvidence.Reference);
            foreach(var lead in Leads) text.AppendLine(lead.Pin+" | L "+N(lead.Length)+" m | area "+N(lead.Area)+" m^2 | projected R "+N(lead.Ohms)+" ohm | projected thermal G "+N(lead.ThermalConductance)+" W/K | hypothetical loss "+(lead.HypotheticalLeadWatts.HasValue?N(lead.HypotheticalLeadWatts.Value)+" W":"NotAvailable: no actual current receipt"));
            text.AppendLine("These uniform straight-cylinder bulk equations are a caller-attributed engineering projection. They are NOT silently added to the actual electrical/thermal graph, so the hypothetical losses must never be added to an accepted energy ledger. Actual macro terminal voltage excludes no newly invented lead drop. Temperature dependence, skin/proximity effect, contact resistance, alloy/plating, bent geometry and heat spreading are omitted. Changing graphic dimensions alone does not change the operating law. Real implementation requires explicit new series nodes/states and an energy-accounted thermal connection, not posthoc correction.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,length_m,area_m2,projected_ohm,projected_W_per_K,actual_terminal_A,hypothetical_loss_W\n");
            foreach(var lead in Leads) text.AppendLine(string.Join(",",lead.Pin,N(lead.Length),N(lead.Area),N(lead.Ohms),N(lead.ThermalConductance),lead.ActualAmps.HasValue?N(lead.ActualAmps.Value):"",lead.HypotheticalLeadWatts.HasValue?N(lead.HypotheticalLeadWatts.Value):""));
            return text.ToString();
        }
    }
}
