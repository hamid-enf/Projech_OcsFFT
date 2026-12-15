using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicInitialFlowReview
    {
        public PhotovoltaicSnapshotReview Snapshot { get; }
        public double Irradiance { get; }
        public double Generation { get; }
        public double Recombination { get; }
        public double Collection { get; }
        public double CarrierRate => Generation-Recombination-Collection;
        public double CarrierEnergyRate { get; }
        public double JunctionRate { get; }
        public double TemperatureRate { get; }
        public double Heat { get; }
        public double Radiation { get; }
        public double AmbientExport { get; }
        public double Absorbed { get; }
        public PhotovoltaicInitialFlowReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count==0) throw new ArgumentException("Actual declared photovoltaic initial fields required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent illuminated junction required.");
            Snapshot=new PhotovoltaicSnapshotReview(run,component,0);
            double v=Snapshot.TerminalVolts,j=Snapshot.JunctionVolts,t=Snapshot.Kelvin,q=Snapshot.CarrierCharge;
            Irradiance=part.Drive.At(0);
            Generation=m.GenerationAmps(Irradiance);
            Collection=m.CollectedAmps(q);
            Recombination=m.RecombinedAmps(q);
            CarrierEnergyRate=m.V("gapEv")*CarrierRate;
            JunctionRate=(Snapshot.LeadAmps-Snapshot.ConductiveAmps)/m.Capacitance(j);
            Absorbed=m.AbsorbedWatts(Irradiance);
            Radiation=m.V("gapEv")*m.V("radiativeFraction")*Recombination;
            double dark=m.ConductiveCurrent(j,t);
            Heat=(v-j)*Snapshot.LeadAmps+j*dark+v*v/m.V("pinLeakOhms")+Absorbed-m.V("gapEv")*Generation+(m.V("gapEv")+j)*Collection+m.V("gapEv")*(1-m.V("radiativeFraction"))*Recombination;
            AmbientExport=m.V("ambientConductance")*(t-part.Environment.At(0));
            TemperatureRate=(Heat-AmbientExport)/m.V("thermalCapacity");
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared initial photovoltaic differential flows\n");
            text.AppendLine(Snapshot.Describe());
            text.AppendLine("Actual incident irradiance "+N(Irradiance)+" W/m²; absorbed optical "+N(Absorbed)+" W");
            text.AppendLine("Generation / collection / recombination "+N(Generation)+" / "+N(Collection)+" / "+N(Recombination)+" A");
            text.AppendLine("Excess-charge rate "+N(CarrierRate)+" C/s; carrier-energy rate "+N(CarrierEnergyRate)+" W; internal junction rate "+N(JunctionRate)+" V/s");
            text.AppendLine("Physical heat / radiation / chamber export "+N(Heat)+" / "+N(Radiation)+" / "+N(AmbientExport)+" W; die rate "+N(TemperatureRate)+" K/s");
            text.AppendLine("These are differential implications at declared initial fields, not accepted interval receipts or reconstructed illumination prehistory. External node voltage derivatives and pin displacement currents are deliberately not guessed. Excess carriers and depletion field can begin out of equilibrium; no hidden DC initialization or source-supplied initial energy is inserted. All optical and thermal boundary values are sampled at actual t=0.");
            return text.ToString();
        }
    }
}
