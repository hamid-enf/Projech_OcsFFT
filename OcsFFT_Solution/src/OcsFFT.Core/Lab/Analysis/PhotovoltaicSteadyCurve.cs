using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicSteadyPoint
    {
        public double Irradiance { get; }
        public double Kelvin { get; }
        public double JunctionVolts { get; }
        public double TerminalVolts { get; }
        public double CarrierCharge { get; }
        public double GenerationAmps { get; }
        public double CollectionAmps { get; }
        public double RecombinationAmps { get; }
        public double DarkAmps { get; }
        public double LeadAmps => DarkAmps+CollectionAmps;
        public double TerminalAmps { get; }
        public double ElectricalOutput => -TerminalVolts*TerminalAmps;
        public double IncidentWatts { get; }
        public double AbsorbedWatts { get; }
        public double RadiationWatts { get; }
        public double PhysicalHeat { get; }
        public double EnergyResidual => AbsorbedWatts-ElectricalOutput-RadiationWatts-PhysicalHeat;
        public double CarrierResidual => GenerationAmps-CollectionAmps-RecombinationAmps;
        public bool TerminalSupported { get; }
        internal PhotovoltaicSteadyPoint(PhotovoltaicModel m,double junction,double irradiance,double kelvin)
        {
            m.RequireJunction(junction);
            m.RequireLight(irradiance);
            m.RequireKelvin(kelvin);
            JunctionVolts=junction;
            Irradiance=irradiance;
            Kelvin=kelvin;
            IncidentWatts=m.IncidentWatts(irradiance);
            AbsorbedWatts=m.AbsorbedWatts(irradiance);
            GenerationAmps=m.GenerationAmps(irradiance);
            double a=m.V("bimolecular"),b=1/m.V("collectionSeconds")+1/m.V("recombinationSeconds");
            CarrierCharge=a>0?2*GenerationAmps/(b+Math.Sqrt(b*b+4*a*GenerationAmps)):GenerationAmps/b;
            m.RequireCarrier(CarrierCharge);
            CollectionAmps=m.CollectedAmps(CarrierCharge);
            RecombinationAmps=m.RecombinedAmps(CarrierCharge);
            DarkAmps=m.ConductiveCurrent(junction,kelvin);
            TerminalVolts=junction+m.LeadResistance(kelvin)*LeadAmps;
            TerminalAmps=LeadAmps+TerminalVolts/m.V("pinLeakOhms");
            TerminalSupported=TerminalVolts>=-m.V("maximumForwardVolts")&&TerminalVolts<=m.V("maximumReverseVolts")&&Math.Abs(TerminalAmps)<=m.V("maximumAmps");
            RadiationWatts=m.V("gapEv")*m.V("radiativeFraction")*RecombinationAmps;
            double genHeat=AbsorbedWatts-m.V("gapEv")*GenerationAmps;
            double colHeat=(m.V("gapEv")+junction)*CollectionAmps;
            double recHeat=m.V("gapEv")*(1-m.V("radiativeFraction"))*RecombinationAmps;
            PhysicalHeat=m.LeadResistance(kelvin)*LeadAmps*LeadAmps+junction*DarkAmps+TerminalVolts*TerminalVolts/m.V("pinLeakOhms")+genHeat+colHeat+recHeat;
        }
    }
    public sealed class PhotovoltaicSteadyCurve
    {
        public IReadOnlyList<PhotovoltaicSteadyPoint> Points { get; }
        public PhotovoltaicSteadyCurve(PhotovoltaicModel model,IEnumerable<double> junctionVoltages,double irradiance,double kelvin)
        {
            if(model==null||junctionVoltages==null) throw new ArgumentNullException();
            var values=junctionVoltages.Take(1001).ToArray();
            if(values.Length<2||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit junction probes required.");
            Points=Array.AsReadOnly(values.Select(v=>new PhotovoltaicSteadyPoint(model,v,irradiance,kelvin)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared isothermal steady-carrier photovoltaic I-V/P-V probe inventory\n");
            text.AppendLine("Explicit junction probes "+Points.Count+"; terminal/current supported projections "+Points.Count(p=>p.TerminalSupported));
            text.AppendLine("Largest sampled electrical output "+N(Points.Max(p=>p.ElectricalOutput))+" W; maximum carrier balance "+N(Points.Max(p=>Math.Abs(p.CarrierResidual)))+" A");
            text.AppendLine("Maximum optical/electrical/heat identity difference "+N(Points.Max(p=>Math.Abs(p.EnergyResidual)))+" W");
            text.AppendLine("Steady excess-carrier charge is the nonnegative quadratic root. Junction voltage is an explicit probe; the surrounding electrical load and thermal equilibrium are not solved. The maximum sampled point is not a continuous maximum-power tracker result, fill-factor certificate, open-circuit/short-circuit interpolation or manufacturer solar rating. Unsupported terminal projections remain flagged and are never installed as actual states. Monochromatic fixed photon energy cannot represent a broadband standard solar spectrum.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("irradiance_W_m2,die_K,junction_V,terminal_V,carrier_C,generation_A,collection_A,recombination_A,dark_A,terminal_A,electrical_output_W,incident_W,absorbed_W,radiation_W,physical_heat_W,carrier_balance_A,energy_identity_W,terminal_supported\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Irradiance),N(p.Kelvin),N(p.JunctionVolts),N(p.TerminalVolts),N(p.CarrierCharge),N(p.GenerationAmps),N(p.CollectionAmps),N(p.RecombinationAmps),N(p.DarkAmps),N(p.TerminalAmps),N(p.ElectricalOutput),N(p.IncidentWatts),N(p.AbsorbedWatts),N(p.RadiationWatts),N(p.PhysicalHeat),N(p.CarrierResidual),N(p.EnergyResidual),p.TerminalSupported));
            return text.ToString();
        }
    }
}
