using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilInitialFlow
    {
        public double CurrentSlope { get; }
        public double PositionSlope { get; }
        public double Acceleration { get; }
        public double KelvinSlope { get; }
        public double PressureSlope { get; }
        public double BranchInput { get; }
        public double StoredPower { get; }
        public double ExportPower { get; }
        public double Closure => BranchInput-StoredPower-ExportPower;
        public MovingCoilInitialFlow(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving-coil initialization required.");
            double v=document.Nodes.Single(n=>n.Id==part.Node("P")).InitialVolts-document.Nodes.Single(n=>n.Id==part.Node("N")).InitialVolts;
            double i=m.V("initialCurrent"),x=m.V("initialPosition"),u=m.V("initialVelocity"),t=m.V("initialKelvin"),pressure=m.V("initialPressure");
            double ambient=part.Environment.Before;
            m.RequireAmbient(ambient);
            double resistance=m.Resistance(t),bl=m.Factor(x),spring=m.SpringForce(x);
            double heat=resistance*i*i+v*v/m.V("leakOhms")+m.V("suspensionDamping")*u*u;
            double chamber=m.V("ambientConductance")*(t-ambient);
            double vent=pressure*pressure/m.V("ventOhms");
            CurrentSlope=(v-resistance*i-bl*u)/m.V("inductance");
            PositionSlope=u;
            Acceleration=(bl*i-spring-(m.V("suspensionDamping")+m.V("acousticDamping"))*u-m.V("pistonArea")*pressure)/m.V("mass");
            KelvinSlope=(heat-chamber)/m.V("thermalCapacity");
            PressureSlope=(m.V("pistonArea")*u-pressure/m.V("ventOhms"))/m.AcousticCompliance;
            BranchInput=v*i+v*v/m.V("leakOhms");
            StoredPower=m.V("inductance")*i*CurrentSlope+m.V("mass")*u*Acceleration+spring*PositionSlope+m.V("thermalCapacity")*KelvinSlope+m.AcousticCompliance*pressure*PressureSlope;
            ExportPower=chamber+m.V("acousticDamping")*u*u+vent;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Explicit initial local vector field, no integration or DC solve\nConditional dI/dt "+N(CurrentSlope)+" A/s, dx/dt "+N(PositionSlope)+" m/s, du/dt "+N(Acceleration)+" m/s², dT/dt "+N(KelvinSlope)+" K/s, dp/dt "+N(PressureSlope)+" Pa/s\nBranch+insulation input "+N(BranchInput)+" W; all non-terminal-capacitor storage rates "+N(StoredPower)+" W; ambient/radiation/vent export "+N(ExportPower)+" W; conditional power identity "+N(Closure)+" W\nTerminal capacitance needs the whole graph voltage derivative; no initial displacement-current receipt is invented. Explicit stored pressure or spring displacement can drive a source-free circuit. These derivatives are local assumptions, not a simulated future trajectory, stable equilibrium or validated initialization.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "dI_Aps,dx_mps,du_mps2,dT_Kps,dp_Paps,branch_leak_input_W,stored_rate_W,export_W,closure_W\n"+string.Join(",",N(CurrentSlope),N(PositionSlope),N(Acceleration),N(KelvinSlope),N(PressureSlope),N(BranchInput),N(StoredPower),N(ExportPower),N(Closure))+"\n";
        }
    }
}
