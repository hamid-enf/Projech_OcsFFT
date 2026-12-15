using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceInitialFlowReview
    {
        public ShuntReferenceSnapshotReview Snapshot { get; }
        public double InitialChargeRate { get; }
        public double InitialJunctionRate { get; }
        public double InitialTemperatureRate { get; }
        public double InitialHeat { get; }
        public double InitialAmbientExport { get; }
        public double InitialAmbientKelvin { get; }
        public double InternalElectricalTime { get; }
        public double? ThermalTime { get; }
        public ShuntReferenceInitialFlowReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<1) throw new ArgumentException("Actual initialized reference state required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            Snapshot=new ShuntReferenceSnapshotReview(run,component,0);
            double v=Snapshot.TerminalVolts,j=Snapshot.JunctionVolts,t=Snapshot.Kelvin;
            InitialAmbientKelvin=part.Environment.At(0);
            InitialChargeRate=Snapshot.LeadAmps-Snapshot.ConductiveAmps;
            InitialJunctionRate=InitialChargeRate/m.Capacitance(j);
            InitialHeat=(v-j)*Snapshot.LeadAmps+j*Snapshot.ConductiveAmps+v*v/m.V("pinLeakOhms");
            InitialAmbientExport=m.V("ambientConductance")*(t-InitialAmbientKelvin);
            InitialTemperatureRate=(InitialHeat-InitialAmbientExport)/m.V("thermalCapacity");
            InternalElectricalTime=m.Capacitance(j)/(1/m.LeadResistance(t)+m.Conductance(j,t));
            ThermalTime=m.V("ambientConductance")>0?m.V("thermalCapacity")/m.V("ambientConductance"):null;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Initial reference constitutive flow implied by declared fields\n");
            text.AppendLine(Snapshot.Describe());
            text.AppendLine("Internal qdot / junction dVdt "+N(InitialChargeRate)+" C/s / "+N(InitialJunctionRate)+" V/s");
            text.AppendLine("Initial heat / signed ambient export "+N(InitialHeat)+" / "+N(InitialAmbientExport)+" W; chamber "+N(InitialAmbientKelvin)+" K");
            text.AppendLine("Die dTdt "+N(InitialTemperatureRate)+" K/s; frozen-terminal electrical time "+N(InternalElectricalTime)+" s; passive chamber thermal time "+(ThermalTime.HasValue?N(ThermalTime.Value):"unbounded with no chamber conductance")+" s");
            text.AppendLine("This is an initial differential implication of actual declared internal and terminal fields, not a simulated prehistory or accepted first-interval receipt. External network voltage derivatives and pin displacement current are deliberately not guessed. A finite initial imbalance is allowed because initialization need not be DC equilibrium. The electrical time holds terminal voltage and temperature fixed; the passive thermal time omits electrothermal feedback. Neither alone determines a safe integration step or proves stability.");
            return text.ToString();
        }
    }
}
