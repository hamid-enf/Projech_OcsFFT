using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilIndependentRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double PinResidual { get; }
        public double PinKcl { get; }
        public double ElectricalResidual { get; }
        public double MechanicalResidual { get; }
        public double PositionResidual { get; }
        public double ThermalResidual { get; }
        public double ReciprocalWorkResidual { get; }
        public double SpringDefect { get; }
        public double StableSpringDefect { get; }
        public double EnergyResidual { get; }
        public double ResidualIdentity { get; }
        public MovingCoilIndependentRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial moving-coil receipt required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving coil required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Seconds=p.Seconds;
            Step=p.Seconds-old.Seconds;
            double S(string key) => p.State(run.Layout,part,key);
            double P(string key) => old.State(run.Layout,part,key);
            double i=S(MovingCoilModel.Current),oi=P(MovingCoilModel.Current),x=S(MovingCoilModel.Position),ox=P(MovingCoilModel.Position);
            double u=S(MovingCoilModel.Velocity),ou=P(MovingCoilModel.Velocity),t=S(MovingCoilModel.Temperature),ot=P(MovingCoilModel.Temperature);
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            double pressure=S(MovingCoilModel.Pressure),oldPressure=P(MovingCoilModel.Pressure);
            double ca=m.V("backVolume")/(m.V("airDensity")*m.V("soundSpeed")*m.V("soundSpeed"));
            double pressureResidual=ca*(pressure-oldPressure)/Step-m.V("pistonArea")*u+pressure/m.V("ventOhms");
            double r=m.V("resistance")*(1+m.V("resistanceAlpha")*(t-m.V("referenceKelvin")));
            double bl=m.V("forceFactor")/(1+x*x/(m.V("factorLength")*m.V("factorLength")));
            double spring=m.V("stiffness")*x+m.V("cubicStiffness")*x*x*x;
            double leak=v/m.V("leakOhms"),cap=m.V("pinFarads")*(v-ov)/Step;
            PinResidual=p.TerminalCurrents[component+":P"]-i-leak-cap;
            PinKcl=p.TerminalCurrents[component+":P"]+p.TerminalCurrents[component+":N"];
            ElectricalResidual=v-r*i-bl*u-m.V("inductance")*(i-oi)/Step;
            MechanicalResidual=m.V("mass")*(u-ou)/Step-bl*i+spring+m.V("pistonArea")*pressure+(m.V("suspensionDamping")+m.V("acousticDamping"))*u;
            PositionResidual=x-ox-Step*u;
            double chamber=part.Environment.At((p.Seconds+old.Seconds)*.5);
            double thermal=m.V("thermalCapacity")*(t-ot),ambient=Step*m.V("ambientConductance")*(t-chamber);
            ThermalResidual=thermal-Step*(r*i*i+v*leak+m.V("suspensionDamping")*u*u)+ambient;
            double field=.5*ca*(pressure*pressure-oldPressure*oldPressure)+.5*m.V("inductance")*(i*i-oi*oi)+.5*m.V("pinFarads")*(v*v-ov*ov);
            double kinetic=.5*m.V("mass")*(u*u-ou*ou);
            double potential=.5*m.V("stiffness")*(x*x-ox*ox)+.25*m.V("cubicStiffness")*(x*x*x*x-ox*ox*ox*ox);
            double fieldDefect=.5*ca*(pressure-oldPressure)*(pressure-oldPressure)+.5*m.V("inductance")*(i-oi)*(i-oi)+.5*m.V("pinFarads")*(v-ov)*(v-ov);
            double kineticDefect=.5*m.V("mass")*(u-ou)*(u-ou);
            SpringDefect=spring*(x-ox)-potential;
            double dx=x-ox;
            StableSpringDefect=.5*m.V("stiffness")*dx*dx+.25*m.V("cubicStiffness")*dx*dx*(3*x*x+2*x*ox+ox*ox);
            double acoustic=Step*(m.V("acousticDamping")*u*u+pressure*pressure/m.V("ventOhms"));
            double input=Step*MovingCoilModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
            EnergyResidual=input-field-kinetic-potential-thermal-fieldDefect-kineticDefect-SpringDefect-ambient-acoustic;
            ReciprocalWorkResidual=Step*(bl*i)*u-Step*(bl*u)*i;
            ResidualIdentity=EnergyResidual-(Step*(i*ElectricalResidual-u*MechanicalResidual)-ThermalResidual-spring*PositionResidual-Step*pressure*pressureResidual);
        }
    }
    public sealed class MovingCoilIndependentReview
    {
        public IReadOnlyList<MovingCoilIndependentRow> Rows { get; }
        public MovingCoilIndependentReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained moving-coil trajectory required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new MovingCoilIndependentRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent moving-coil state/current/work reconstruction\n");
            text.AppendLine("Maximum pin reconstruction / KCL "+N(Rows.Max(p=>Math.Abs(p.PinResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.PinKcl)))+" A");
            text.AppendLine("Maximum electrical / mechanical / kinematic / thermal residual "+N(Rows.Max(p=>Math.Abs(p.ElectricalResidual)))+" V / "+N(Rows.Max(p=>Math.Abs(p.MechanicalResidual)))+" N / "+N(Rows.Max(p=>Math.Abs(p.PositionResidual)))+" m / "+N(Rows.Max(p=>Math.Abs(p.ThermalResidual)))+" J");
            text.AppendLine("Accumulated work residual "+N(Rows.Sum(p=>p.EnergyResidual))+" J; maximum residual-work identity "+N(Rows.Max(p=>Math.Abs(p.ResidualIdentity)))+" J");
            text.AppendLine("Minimum stable convex-suspension defect "+N(Rows.Min(p=>p.StableSpringDefect))+" J; maximum stable-vs-difference defect discrepancy "+N(Rows.Max(p=>Math.Abs(p.StableSpringDefect-p.SpringDefect)))+" J");
            text.AppendLine("Maximum force-work minus back-EMF work "+N(Rows.Max(p=>Math.Abs(p.ReciprocalWorkResidual)))+" J");
            text.AppendLine("Does not invoke the stamp evaluator. The stable convex defect expression makes nonnegativity explicit and exposes cancellation in energy differences. Force and back EMF use identical actual Bl(x), so reversible exchange cancels without inventing magnet power. Numerical defects and equation residual work remain separate from dissipative or acoustic power. No execution, manufacturer calibration or residual acceptance threshold is implied by this authored review.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,pin_residual_A,pin_KCL_A,electrical_V,mechanical_N,kinematic_m,thermal_J,reciprocal_work_J,spring_defect_J,stable_spring_defect_J,energy_residual_J,residual_identity_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.PinResidual),N(p.PinKcl),N(p.ElectricalResidual),N(p.MechanicalResidual),N(p.PositionResidual),N(p.ThermalResidual),N(p.ReciprocalWorkResidual),N(p.SpringDefect),N(p.StableSpringDefect),N(p.EnergyResidual),N(p.ResidualIdentity)));
            return text.ToString();
        }
    }
}
