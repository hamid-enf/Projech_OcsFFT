using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricInitialFlow
    {
        public double Volts { get; }
        public double Amps { get; }
        public double Hot { get; }
        public double Cold { get; }
        public double CurrentSlope { get; }
        public double HotSlope { get; }
        public double ColdSlope { get; }
        public double HotExport { get; }
        public double ColdExport { get; }
        public double ElectricalBranchPower { get; }
        public double MagneticStorageRate { get; }
        public double ThermalStorageRate { get; }
        public double Closure { get; }
        public ThermoelectricInitialFlow(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Explicit independent reciprocal module required.");
            Volts=document.Nodes.Single(n=>n.Id==part.Node("P")).InitialVolts-document.Nodes.Single(n=>n.Id==part.Node("N")).InitialVolts;
            Amps=m.V("initialCurrent");
            Hot=m.V("initialHotKelvin");
            Cold=m.V("initialColdKelvin");
            m.RequireAmbient(part.Environment.Before);
            double resistance=m.Resistance(Hot,Cold),alpha=m.V("seebeck");
            double irreversible=resistance*Amps*Amps+Volts*Volts/m.V("leakOhms");
            double q=m.V("conductance")*(Hot-Cold);
            HotExport=m.V("hotAmbientConductance")*(Hot-part.Environment.Before-m.V("hotAmbientOffset"));
            ColdExport=m.V("coldAmbientConductance")*(Cold-part.Environment.Before-m.V("coldAmbientOffset"));
            CurrentSlope=(Volts-alpha*(Hot-Cold)-resistance*Amps)/m.V("inductance");
            double hotDrive=alpha*Hot*Amps+irreversible*.5-q-HotExport;
            double coldDrive=-alpha*Cold*Amps+irreversible*.5+q-ColdExport;
            HotSlope=hotDrive/m.V("hotCapacity");
            ColdSlope=coldDrive/m.V("coldCapacity");
            ElectricalBranchPower=Volts*Amps+Volts*Volts/m.V("leakOhms");
            MagneticStorageRate=m.V("inductance")*Amps*CurrentSlope;
            ThermalStorageRate=hotDrive+coldDrive;
            Closure=ElectricalBranchPower-MagneticStorageRate-ThermalStorageRate-HotExport-ColdExport;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "Pre-solve conditional initial vector field\nExplicit P-N "+N(Volts)+" V, branch "+N(Amps)+" A, hot/cold "+N(Hot)+" / "+N(Cold)+" K\nConditional dI/dt "+N(CurrentSlope)+" A/s; dTh/dt, dTc/dt "+N(HotSlope)+" / "+N(ColdSlope)+" K/s\nHot/cold initial contact export "+N(HotExport)+" / "+N(ColdExport)+" W\nBranch+leak input "+N(ElectricalBranchPower)+" W; magnetic storage rate "+N(MagneticStorageRate)+" W; two-face storage rate "+N(ThermalStorageRate)+" W; conditional power identity "+N(Closure)+" W\nThis is a local constitutive vector field at explicit initialization, not an executed integration, solved DC point or accepted current receipt. Terminal capacitive displacement needs the whole electrical graph derivative and is intentionally excluded rather than invented. No future trajectory, stable equilibrium or initial source compatibility is inferred. A large slope can be real release of declared initial energy, not evidence of a solver fault.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "volts,branch_A,hot_K,cold_K,conditional_dI_Aps,conditional_dTh_Kps,conditional_dTc_Kps,hot_export_W,cold_export_W,branch_leak_input_W,magnetic_rate_W,thermal_rate_W,closure_W\n"+string.Join(",",N(Volts),N(Amps),N(Hot),N(Cold),N(CurrentSlope),N(HotSlope),N(ColdSlope),N(HotExport),N(ColdExport),N(ElectricalBranchPower),N(MagneticStorageRate),N(ThermalStorageRate),N(Closure))+"\n";
        }
    }
}
